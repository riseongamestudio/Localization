using System;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace RiseOn.Localization.Editor {
    // Desktop OAuth clients are public clients. The installed-app secret is embedded by design;
    // the refresh token is the only credential persisted and it never enters the project.
    internal static class GoogleSheetsTranslation {
        private const string ClientId = "382316618008-99vbe567e8ujib7c0n6084jmvnbk19c1.apps.googleusercontent.com";
        private const string ClientSecret = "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";
        private const string Scope = "https://www.googleapis.com/auth/drive.file";
        private const string RefreshKey = "riseon.localization.google.refresh-token";
        internal static bool HasSession => !string.IsNullOrEmpty(EditorPrefs.GetString(RefreshKey, ""));
        internal static void SignOut() => EditorPrefs.DeleteKey(RefreshKey);
        internal static Task SignIn(CancellationToken token) => Session.SignIn(token);

        internal sealed class Session {
            private string accessToken;
            private readonly string spreadsheetId;
            private int row = 1;
            private Session(string token, string id) { accessToken = token; spreadsheetId = id; }
            internal static async Task SignIn(CancellationToken token) { await OAuth(token); }

            internal static async Task<Session> Create(CancellationToken token) {
                var refresh = EditorPrefs.GetString(RefreshKey, "");
                var access = string.IsNullOrEmpty(refresh) ? await OAuth(token) : await Refresh(refresh, token);
                var id = await CallCreate(access, token);
                return new Session(access, id);
            }

            internal async Task<string> Translate(string source, string from, string to, CancellationToken token) {
                var current = Interlocked.Increment(ref row);
                var range = "A" + current + ":B" + current;
                var formula = "=GOOGLETRANSLATE(A" + current + ",\"" + EscapeFormula(Language(from)) + "\",\"" + EscapeFormula(Language(to)) + "\")";
                await RequestJson("POST", "https://sheets.googleapis.com/v4/spreadsheets/" + spreadsheetId + "/values:batchUpdate", new JObject {
                    ["valueInputOption"] = "USER_ENTERED",
                    ["data"] = new JArray(new JObject { ["range"] = range, ["values"] = new JArray(new JArray(source, formula)) })
                }, token);
                for (var attempt = 0; attempt < 30; attempt++) {
                    token.ThrowIfCancellationRequested();
                    await Task.Delay(TimeSpan.FromMilliseconds(250), token);
                    var response = await RequestJson("GET", "https://sheets.googleapis.com/v4/spreadsheets/" + spreadsheetId + "/values/" + range + "?valueRenderOption=FORMATTED_VALUE", null, token);
                    var value = (string)response["values"]?[0]?[1];
                    if (!string.IsNullOrWhiteSpace(value) && !string.Equals(value, "Loading…", StringComparison.OrdinalIgnoreCase) && !string.Equals(value, "Loading...", StringComparison.OrdinalIgnoreCase)) return value;
                }
                throw new TimeoutException("Google Sheets GOOGLETRANSLATE remained Loading after 7.5 seconds.");
            }

            internal async Task Dispose() {
                if (string.IsNullOrEmpty(spreadsheetId)) return;
                await RequestJson("DELETE", "https://www.googleapis.com/drive/v3/files/" + spreadsheetId, null, CancellationToken.None);
            }

            private async Task<JObject> RequestJson(string method, string url, JObject body, CancellationToken token) {
                using var request = new UnityWebRequest(url, method);
                if (body != null) request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body.ToString(Newtonsoft.Json.Formatting.None)));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Authorization", "Bearer " + accessToken);
                if (body != null) request.SetRequestHeader("Content-Type", "application/json");
                await Send(request, token);
                if (request.responseCode == 401) throw new InvalidOperationException("Google session expired. Sign out and sign in again; no automatic retry was attempted.");
                if (request.result != UnityWebRequest.Result.Success) throw new InvalidOperationException("Google Sheets request failed (HTTP " + request.responseCode + "): " + request.downloadHandler.text);
                return string.IsNullOrEmpty(request.downloadHandler.text) ? new JObject() : JObject.Parse(request.downloadHandler.text);
            }

            private static string EscapeFormula(string value) => (value ?? "").Replace("\"", "\"\"");
            private static string Language(string tag) => string.IsNullOrEmpty(tag) ? "auto" : tag.Split('-')[0];
            private static async Task Send(UnityWebRequest request, CancellationToken token) {
                var operation = request.SendWebRequest();
                while (!operation.isDone) { token.ThrowIfCancellationRequested(); await Task.Yield(); }
                token.ThrowIfCancellationRequested();
            }

            private static async Task<string> OAuth(CancellationToken token) {
                if (string.IsNullOrEmpty(ClientId)) throw new InvalidOperationException("Google OAuth client is not configured.");
                using var listener = new HttpListener();
                var port = GetFreePort();
                var redirect = "http://localhost:" + port + "/";
                listener.Prefixes.Add(redirect);
                listener.Start();
                var state = RandomUrl(32); var verifier = RandomUrl(64);
                using var sha = SHA256.Create();
                var challenge = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                var auth = "https://accounts.google.com/o/oauth2/v2/auth?client_id=" + Uri.EscapeDataString(ClientId) + "&redirect_uri=" + Uri.EscapeDataString(redirect) + "&response_type=code&scope=" + Uri.EscapeDataString(Scope) + "&access_type=offline&prompt=consent&state=" + Uri.EscapeDataString(state) + "&code_challenge=" + challenge + "&code_challenge_method=S256";
                Application.OpenURL(auth);
                var contextTask = listener.GetContextAsync();
                var completed = await Task.WhenAny(contextTask, Task.Delay(TimeSpan.FromMinutes(2), token));
                if (completed != contextTask) throw new TimeoutException("Google sign-in timed out after two minutes.");
                var context = await contextTask;
                var query = context.Request.QueryString;
                var page = Encoding.UTF8.GetBytes("<html><body>RiseOn Localization sign-in complete. You may close this tab.</body></html>");
                context.Response.ContentType = "text/html"; context.Response.ContentLength64 = page.Length; await context.Response.OutputStream.WriteAsync(page, 0, page.Length); context.Response.Close();
                if (!string.Equals(query["state"], state, StringComparison.Ordinal)) throw new InvalidOperationException("Google OAuth state validation failed.");
                var code = query["code"]; if (string.IsNullOrEmpty(code)) throw new InvalidOperationException("Google OAuth did not return an authorization code.");
                var tokenResponse = await PostForm("https://oauth2.googleapis.com/token", new Dictionary<string,string> { ["code"] = code, ["client_id"] = ClientId, ["client_secret"] = ClientSecret, ["redirect_uri"] = redirect, ["grant_type"] = "authorization_code", ["code_verifier"] = verifier }, token);
                var refresh = (string)tokenResponse["refresh_token"];
                if (string.IsNullOrEmpty(refresh)) throw new InvalidOperationException("Google OAuth did not return a refresh token.");
                EditorPrefs.SetString(RefreshKey, refresh);
                return (string)tokenResponse["access_token"] ?? throw new InvalidOperationException("Google OAuth did not return an access token.");
            }

            private static async Task<string> Refresh(string refresh, CancellationToken token) {
                var response = await PostForm("https://oauth2.googleapis.com/token", new Dictionary<string,string> { ["refresh_token"] = refresh, ["client_id"] = ClientId, ["client_secret"] = ClientSecret, ["grant_type"] = "refresh_token" }, token);
                return (string)response["access_token"] ?? throw new InvalidOperationException("Google refresh token did not return an access token.");
            }

            private static async Task<JObject> PostForm(string url, Dictionary<string,string> values, CancellationToken token) {
                var encoded = new StringBuilder();
                foreach (var value in values) { if (encoded.Length > 0) encoded.Append('&'); encoded.Append(Uri.EscapeDataString(value.Key)).Append('=').Append(Uri.EscapeDataString(value.Value)); }
                using var request = new UnityWebRequest(url, "POST") { uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(encoded.ToString())), downloadHandler = new DownloadHandlerBuffer() };
                request.SetRequestHeader("Content-Type", "application/x-www-form-urlencoded");
                await Send(request, token);
                if (request.result != UnityWebRequest.Result.Success) throw new InvalidOperationException("Google OAuth request failed (HTTP " + request.responseCode + ").");
                return JObject.Parse(request.downloadHandler.text);
            }

            private static async Task<string> CallCreate(string access, CancellationToken token) {
                using var request = new UnityWebRequest("https://sheets.googleapis.com/v4/spreadsheets", "POST") { uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(new JObject { ["properties"] = new JObject { ["title"] = "RiseOn Localization temporary translation" } }.ToString(Newtonsoft.Json.Formatting.None))), downloadHandler = new DownloadHandlerBuffer() };
                request.SetRequestHeader("Authorization", "Bearer " + access); request.SetRequestHeader("Content-Type", "application/json");
                await Send(request, token);
                if (request.result != UnityWebRequest.Result.Success) throw new InvalidOperationException("Google Sheets create failed (HTTP " + request.responseCode + "): " + request.downloadHandler.text);
                return (string)JObject.Parse(request.downloadHandler.text)["spreadsheetId"] ?? throw new FormatException("Google Sheets create returned no spreadsheetId.");
            }

            private static int GetFreePort() { var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); listener.Start(); var port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop(); return port; }
            private static string RandomUrl(int length) { var bytes = new byte[length]; using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes); return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }
        }
    }
}

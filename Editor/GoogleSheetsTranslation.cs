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

        internal sealed class RequestFailure : InvalidOperationException {
            internal readonly long Status;
            internal RequestFailure(long status) : base("Google request failed (HTTP " + status + "). Check account permissions or quota; the batch stopped without retry.") { Status = status; }
        }
        internal delegate Task<JObject> Transport(string method, string url, string body, string bearer, string contentType, CancellationToken token);
        internal sealed class Client {
            internal string sheets = "https://sheets.googleapis.com/v4/spreadsheets";
            internal string drive = "https://www.googleapis.com/drive/v3/files";
            internal string authorize = "https://accounts.google.com/o/oauth2/v2/auth";
            internal string exchange = "https://oauth2.googleapis.com/token";
            internal Transport send = Send;
            internal Func<string> loadRefresh = () => EditorPrefs.GetString(RefreshKey, "");
            internal Action<string> saveRefresh = value => EditorPrefs.SetString(RefreshKey, value);
            internal Action<string> open = url => Application.OpenURL(url);
            internal TimeSpan authTimeout = TimeSpan.FromMinutes(2);
            internal TimeSpan pollInterval = TimeSpan.FromSeconds(1);
            internal TimeSpan resultTimeout = TimeSpan.FromSeconds(30);
            internal bool limitQuota = true;
        }
        private static readonly Queue<DateTime> reads = new();
        private static readonly Queue<DateTime> writes = new();
        private static async Task TakeQuota(bool read, CancellationToken token) {
            var queue = read ? reads : writes;
            while (true) {
                token.ThrowIfCancellationRequested();
                var now = DateTime.UtcNow;
                while (queue.Count > 0 && (now - queue.Peek()).TotalSeconds >= 60) queue.Dequeue();
                if (queue.Count < 55) { queue.Enqueue(now); return; }
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(0.05, 60 - (now - queue.Peek()).TotalSeconds)), token);
            }
        }
        private static async Task<JObject> Send(string method, string url, string body, string bearer, string contentType, CancellationToken token) {
            using var request = new UnityWebRequest(url, method) { downloadHandler = new DownloadHandlerBuffer(), timeout = 45 };
            if (body != null) { request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)); request.SetRequestHeader("Content-Type", contentType); }
            if (!string.IsNullOrEmpty(bearer)) request.SetRequestHeader("Authorization", "Bearer " + bearer);
            var operation = request.SendWebRequest();
            while (!operation.isDone) { if (token.IsCancellationRequested) { request.Abort(); token.ThrowIfCancellationRequested(); } await Task.Yield(); }
            token.ThrowIfCancellationRequested();
            if (request.result is not UnityWebRequest.Result.Success) throw new RequestFailure(request.responseCode);
            return string.IsNullOrEmpty(request.downloadHandler.text) ? new JObject() : JObject.Parse(request.downloadHandler.text);
        }
        private static Task<JObject> Json(Client client, string method, string url, JObject body, string access, CancellationToken token) {
            return client.send(method, url, body?.ToString(Newtonsoft.Json.Formatting.None), access, "application/json", token);
        }
        internal static string Language(string tag) {
            if (string.IsNullOrWhiteSpace(tag)) return "auto";
            var parts = tag.Replace('_', '-').ToLowerInvariant().Split('-');
            if (parts[0] is "zh") {
                foreach (var part in parts) if (part is "hans") return "zh-CN";
                foreach (var part in parts) if (part is "hant") return "zh-TW";
                if (parts.Length > 1 && parts[1] is "cn" or "sg") return "zh-CN";
                if (parts.Length > 1 && parts[1] is "tw" or "hk" or "mo") return "zh-TW";
                throw new NotSupportedException("Chinese translation needs an explicit Hans/Hant script or supported region.");
            }
            return parts[0] switch {
                "en" or "vi" or "ja" or "ko" or "fr" or "de" or "es" or "pt" or "ru" or "th" or "id" or "tr" or "ar" => parts[0],
                _ => throw new NotSupportedException("Google free translation has no verified language mapping for " + tag + ".")
            };
        }
        internal sealed class Session {
            private static string Language(string tag) => GoogleSheetsTranslation.Language(tag);
            private sealed class Pending {
                internal string source, from, to;
                internal CancellationToken token;
                internal readonly TaskCompletionSource<string> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            private readonly Client client;
            private readonly string access;
            private readonly string spreadsheet;
            private readonly int sheet;
            private readonly Queue<Pending> pending = new();
            private bool flushing;
            private Exception stopped;
            private int nextRow;
            private int rows = 1000;
            internal string SpreadsheetId => spreadsheet;
            private Session(Client client, string access, string spreadsheet, int sheet) { this.client = client; this.access = access; this.spreadsheet = spreadsheet; this.sheet = sheet; }
            internal static async Task SignIn(CancellationToken token) { await Authorize(new Client(), token); }
            internal static async Task<Session> Create(CancellationToken token, Client client = null) {
                client ??= new Client();
                var refresh = client.loadRefresh();
                var access = string.IsNullOrEmpty(refresh) ? await Authorize(client, token) : await Refresh(client, refresh, token);
                if (client.limitQuota) await TakeQuota(false, token);
                var result = await Json(client, "POST", client.sheets, new JObject {
                    ["properties"] = new JObject { ["title"] = "RiseOn Localization temporary translation", ["locale"] = "en_US" },
                    ["sheets"] = new JArray(new JObject { ["properties"] = new JObject { ["sheetId"] = 0, ["gridProperties"] = new JObject { ["rowCount"] = 1000, ["columnCount"] = 2 } } })
                }, access, token);
                var id = (string)result["spreadsheetId"] ?? throw new FormatException("Google Sheets returned no spreadsheet ID.");
                return new Session(client, access, id, (int?)result["sheets"]?[0]?["properties"]?["sheetId"] ?? throw new FormatException("Google Sheets returned no sheet ID."));
            }
            internal Task<string> Translate(string source, string from, string to, CancellationToken token) {
                token.ThrowIfCancellationRequested();
                if (stopped != null) return Task.FromException<string>(stopped);
                var item = new Pending { source = source ?? "", from = Language(from), to = Language(to), token = token };
                pending.Enqueue(item);
                if (!flushing) { flushing = true; Flush(); }
                return item.completion.Task;
            }
            private async void Flush() {
                var batch = new List<Pending>();
                try {
                    // Let every cell/Smart branch enter the same request wave before sending.
                    await Task.Yield();
                    while (pending.Count > 0) {
                        batch.Clear(); var bytes = 0;
                        while (pending.Count > 0 && batch.Count < 100 && bytes < 1000000) {
                            var item = pending.Dequeue();
                            if (item.token.IsCancellationRequested) { item.completion.TrySetCanceled(); continue; }
                            bytes += Encoding.UTF8.GetByteCount(item.source); batch.Add(item);
                        }
                        if (batch.Count is 0) continue;
                        var values = await Execute(batch, batch[0].token);
                        for (var index = 0; index < batch.Count; index++) {
                            if (values[index] is Exception error) batch[index].completion.TrySetException(error);
                            else if (batch[index].token.IsCancellationRequested) batch[index].completion.TrySetCanceled();
                            else batch[index].completion.TrySetResult((string)values[index]);
                        }
                    }
                } catch (Exception error) {
                    stopped = error;
                    foreach (var item in batch) item.completion.TrySetException(error);
                    while (pending.Count > 0) pending.Dequeue().completion.TrySetException(error);
                } finally { flushing = false; }
            }
            private async Task<object[]> Execute(List<Pending> batch, CancellationToken token) {
                var first = nextRow; nextRow += batch.Count;
                var requests = new JArray();
                if (nextRow > rows) { requests.Add(new JObject { ["appendDimension"] = new JObject { ["sheetId"] = sheet, ["dimension"] = "ROWS", ["length"] = nextRow - rows } }); rows = nextRow; }
                var cells = new JArray();
                for (var index = 0; index < batch.Count; index++) {
                    var item = batch[index];
                    cells.Add(new JObject { ["values"] = new JArray(
                        new JObject { ["userEnteredValue"] = new JObject { ["stringValue"] = item.source } },
                        new JObject { ["userEnteredValue"] = new JObject { ["formulaValue"] = "=GOOGLETRANSLATE(A" + (first + index + 1) + ",\"" + item.from + "\",\"" + item.to + "\")" } }) });
                }
                requests.Add(new JObject { ["updateCells"] = new JObject { ["start"] = new JObject { ["sheetId"] = sheet, ["rowIndex"] = first, ["columnIndex"] = 0 }, ["rows"] = cells, ["fields"] = "userEnteredValue" } });
                if (client.limitQuota) await TakeQuota(false, token);
                await Json(client, "POST", client.sheets + "/" + spreadsheet + ":batchUpdate", new JObject { ["requests"] = requests }, access, token);
                var deadline = DateTime.UtcNow + client.resultTimeout;
                var output = new object[batch.Count];
                while (DateTime.UtcNow < deadline) {
                    await Task.Delay(client.pollInterval, token);
                    if (client.limitQuota) await TakeQuota(true, token);
                    var url = client.sheets + "/" + spreadsheet + "?ranges=" + Uri.EscapeDataString("B" + (first + 1) + ":B" + nextRow) + "&fields=sheets(data(rowData(values(effectiveValue))))";
                    var response = await Json(client, "GET", url, null, access, token);
                    var data = response["sheets"]?[0]?["data"]?[0]?["rowData"] as JArray;
                    var waiting = false;
                    for (var index = 0; index < batch.Count; index++) {
                        var effective = data != null && index < data.Count ? data[index]?["values"]?[0]?["effectiveValue"] : null;
                        if (effective?["errorValue"] is JObject error) {
                            if ((string)error["type"] is "LOADING") { waiting = true; continue; }
                            output[index] = new InvalidOperationException("Google Sheets cell failed (" + (string)error["type"] + "): " + (string)error["message"] + "; the target remains unchanged.");
                        } else if (effective?["stringValue"]?.Type is JTokenType.String && !string.IsNullOrWhiteSpace((string)effective["stringValue"])) output[index] = (string)effective["stringValue"];
                        else waiting = true;
                    }
                    if (!waiting) return output;
                }
                throw new TimeoutException("Google Sheets formulas did not finish within " + client.resultTimeout.TotalSeconds + " seconds.");
            }
            internal async Task Dispose() {
                if (flushing || pending.Count > 0) throw new InvalidOperationException("Wait for the translation batch before deleting its spreadsheet.");
                await Json(client, "DELETE", client.drive + "/" + spreadsheet, null, access, CancellationToken.None);
            }
            internal async Task<bool> VerifyDeleted(CancellationToken token) {
                try { await Json(client, "GET", client.drive + "/" + spreadsheet + "?fields=id", null, access, token); return false; }
                catch (RequestFailure error) when (error.Status is 404) { return true; }
            }
        }
        internal static async Task<string> Authorize(Client client, CancellationToken token) {
            using var listener = new HttpListener();
            var portListener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); portListener.Start();
            var port = ((IPEndPoint)portListener.LocalEndpoint).Port; portListener.Stop();
            var redirect = "http://127.0.0.1:" + port + "/";
            listener.Prefixes.Add(redirect); listener.Start();
            var state = RandomUrl(32); var verifier = RandomUrl(64);
            using var sha = SHA256.Create();
            var challenge = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var auth = client.authorize + "?client_id=" + Uri.EscapeDataString(ClientId) + "&redirect_uri=" + Uri.EscapeDataString(redirect) + "&response_type=code&scope=" + Uri.EscapeDataString(Scope) + "&access_type=offline&prompt=consent&state=" + state + "&code_challenge=" + challenge + "&code_challenge_method=S256";
            client.open(auth);
            var receive = listener.GetContextAsync();
            if (await Task.WhenAny(receive, Task.Delay(client.authTimeout, token)) != receive) { token.ThrowIfCancellationRequested(); throw new TimeoutException("Google sign-in timed out."); }
            var context = await receive;
            var query = context.Request.QueryString;
            var valid = string.Equals(query["state"], state, StringComparison.Ordinal) && !string.IsNullOrEmpty(query["code"]) && string.IsNullOrEmpty(query["error"]);
            var page = Encoding.UTF8.GetBytes(valid ? "RiseOn Localization: authorization received. You may close this tab." : "RiseOn Localization: authorization failed. Return to Unity for details.");
            context.Response.StatusCode = valid ? 200 : 400; context.Response.ContentLength64 = page.Length;
            await context.Response.OutputStream.WriteAsync(page, 0, page.Length); context.Response.Close();
            if (!string.Equals(query["state"], state, StringComparison.Ordinal)) throw new InvalidOperationException("Google OAuth state validation failed.");
            if (!valid) throw new InvalidOperationException("Google authorization was denied or returned no code.");
            var response = await Form(client, new Dictionary<string, string> { ["code"] = query["code"], ["client_id"] = ClientId, ["client_secret"] = ClientSecret, ["redirect_uri"] = redirect, ["grant_type"] = "authorization_code", ["code_verifier"] = verifier }, token);
            var refresh = (string)response["refresh_token"];
            var access = (string)response["access_token"];
            if (string.IsNullOrEmpty(refresh) || string.IsNullOrEmpty(access)) throw new FormatException("Google OAuth returned no refresh/access token.");
            client.saveRefresh(refresh); return access;
        }
        private static async Task<string> Refresh(Client client, string refresh, CancellationToken token) {
            var response = await Form(client, new Dictionary<string, string> { ["refresh_token"] = refresh, ["client_id"] = ClientId, ["client_secret"] = ClientSecret, ["grant_type"] = "refresh_token" }, token);
            return (string)response["access_token"] ?? throw new FormatException("Google refresh returned no access token.");
        }
        private static Task<JObject> Form(Client client, Dictionary<string, string> values, CancellationToken token) {
            var body = new StringBuilder();
            foreach (var pair in values) { if (body.Length > 0) body.Append('&'); body.Append(Uri.EscapeDataString(pair.Key)).Append('=').Append(Uri.EscapeDataString(pair.Value)); }
            return client.send("POST", client.exchange, body.ToString(), null, "application/x-www-form-urlencoded", token);
        }
        private static string RandomUrl(int length) {
            var bytes = new byte[length]; using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
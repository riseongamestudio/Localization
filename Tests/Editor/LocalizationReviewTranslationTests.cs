using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;
using RiseOn.Localization.Editor;

namespace RiseOn.Localization.Tests {
    internal sealed class LocalizationReviewTranslationTests {
        [UnityTest] public IEnumerator SheetsTransportAndBatchAcceptance() {
            return Wait(Run());
            async Task Run() {
                await BatchPreservesLiteralSourceAndDistinctChineseFormulas();
                foreach (var type in new[] { "ERROR", "N_A", "VALUE" }) await TypedCellErrorsFailTheTranslation(type);
                await LoadingIsPolledAsOneRangeAndBoundedWavesHaveOneHundredRows();
                await QuotaFailureStopsQueuedAndFutureRequestsWithoutRetry();
            }
        }
        [UnityTest] public IEnumerator OAuthLoopbackAcceptance() {
            return Wait(Run());
            async Task Run() {
                foreach (var outcome in new[] { "success", "wrong-state", "denied" }) await OAuthLoopbackValidatesStateAndPkceWithoutAccountState(outcome);
                await OAuthTimeoutAndCancellationDoNotExchangeTokens();
            }
        }
        private static IEnumerator Wait(Task task) {
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }
        private static async Task<T> Failure<T>(Func<Task> action) where T : Exception {
            try { await action(); } catch (T error) { return error; }
            throw new AssertionException("Expected " + typeof(T).Name);
        }
        private sealed class Sheets {
            internal readonly List<JObject> writes = new();
            internal int reads, deletes;
            internal JObject creation;
            internal string error;
            internal bool loading;
            internal long failure;
            private int count;
            internal GoogleSheetsTranslation.Client Client() {
                return new GoogleSheetsTranslation.Client {
                    limitQuota = false, pollInterval = TimeSpan.FromMilliseconds(1), resultTimeout = TimeSpan.FromSeconds(1),
                    loadRefresh = () => "mock-refresh", saveRefresh = _ => Assert.Fail("Refresh must not rewrite credentials."), send = Send
                };
            }
            private Task<JObject> Send(string method, string url, string body, string bearer, string contentType, CancellationToken token) {
                token.ThrowIfCancellationRequested();
                if (url.EndsWith("/token", StringComparison.Ordinal)) return Task.FromResult(new JObject { ["access_token"] = "mock-access" });
                if (method is "DELETE") { deletes++; return Task.FromResult(new JObject()); }
                if (url.Contains("drive/v3/files", StringComparison.Ordinal)) throw new GoogleSheetsTranslation.RequestFailure(404);
                if (method is "POST" && url.EndsWith("/spreadsheets", StringComparison.Ordinal)) {
                    creation = JObject.Parse(body);
                    return Task.FromResult(JObject.Parse("{\"spreadsheetId\":\"mock-sheet\",\"sheets\":[{\"properties\":{\"sheetId\":0}}]}"));
                }
                if (method is "POST") {
                    if (failure is not 0) throw new GoogleSheetsTranslation.RequestFailure(failure);
                    var json = JObject.Parse(body); writes.Add(json);
                    count = ((JArray)json["requests"].Last["updateCells"]["rows"]).Count;
                    return Task.FromResult(new JObject());
                }
                reads++;
                var rows = new JArray();
                for (var index = 0; index < count; index++) {
                    var value = loading && reads is 1 ? new JObject { ["errorValue"] = new JObject { ["type"] = "LOADING" } }
                        : error != null ? new JObject { ["errorValue"] = new JObject { ["type"] = error, ["message"] = "Formula parse error." } }
                        : new JObject { ["stringValue"] = "translated " + index };
                    rows.Add(new JObject { ["values"] = new JArray(new JObject { ["effectiveValue"] = value }) });
                }
                return Task.FromResult(new JObject { ["sheets"] = new JArray(new JObject { ["data"] = new JArray(new JObject { ["rowData"] = rows }) }) });
            }
        }
        private async Task BatchPreservesLiteralSourceAndDistinctChineseFormulas() {
            var mock = new Sheets(); var session = await GoogleSheetsTranslation.Session.Create(CancellationToken.None, mock.Client());
            try {
                Assert.That((string)mock.creation["properties"]?["locale"], Is.EqualTo("en_US"), "Comma-separated formula syntax must not inherit the account locale.");
                var sources = new[] { "=1+1", "00123", "01/02" };
                var jobs = sources.SelectMany(source => new[] { "zh-Hans", "zh-Hant" }.Select(locale => session.Translate(source, "en", locale, CancellationToken.None))).ToArray();
                await Task.WhenAll(jobs);
                Assert.That(mock.writes, Has.Count.EqualTo(1)); Assert.That(mock.reads, Is.EqualTo(1));
                var rows = (JArray)mock.writes[0]["requests"][0]["updateCells"]["rows"];
                Assert.That(rows, Has.Count.EqualTo(6));
                for (var index = 0; index < rows.Count; index++) {
                    Assert.That((string)rows[index]["values"][0]["userEnteredValue"]["stringValue"], Is.EqualTo(sources[index / 2]));
                    Assert.That((string)rows[index]["values"][1]["userEnteredValue"]["formulaValue"], Does.Contain(index % 2 is 0 ? "zh-CN" : "zh-TW"));
                }
            } finally { await session.Dispose(); }
            Assert.That(mock.deletes, Is.EqualTo(1)); Assert.That(await session.VerifyDeleted(CancellationToken.None), Is.True);
        }
        private async Task TypedCellErrorsFailTheTranslation(string type) {
            var mock = new Sheets { error = type };
            var failure = await Failure<InvalidOperationException>(async () => {
                var session = await GoogleSheetsTranslation.Session.Create(CancellationToken.None, mock.Client());
                try { await session.Translate("Hello", "en", "ar", CancellationToken.None); }
                finally { await session.Dispose(); }
            });
            Assert.That(failure.Message, Does.Contain("(" + type + ")").And.Contain("Formula parse error."));
            Assert.That(mock.deletes, Is.EqualTo(1));
        }
        private async Task LoadingIsPolledAsOneRangeAndBoundedWavesHaveOneHundredRows() {
            var mock = new Sheets { loading = true }; var session = await GoogleSheetsTranslation.Session.Create(CancellationToken.None, mock.Client());
            try {
                await Task.WhenAll(Enumerable.Range(0, 205).Select(index => session.Translate("Hello " + index, "en", "th", CancellationToken.None)));
                Assert.That(mock.writes.Select(write => ((JArray)write["requests"].Last["updateCells"]["rows"]).Count), Is.EqualTo(new[] { 100, 100, 5 }));
                Assert.That(mock.reads, Is.EqualTo(4));
            } finally { await session.Dispose(); }
        }
        private async Task QuotaFailureStopsQueuedAndFutureRequestsWithoutRetry() {
            var mock = new Sheets { failure = 429 }; var session = await GoogleSheetsTranslation.Session.Create(CancellationToken.None, mock.Client());
            try {
                var jobs = Enumerable.Range(0, 205).Select(index => session.Translate("Hello " + index, "en", "vi", CancellationToken.None)).ToArray();
                try { await Task.WhenAll(jobs); Assert.Fail("Quota error must fail the wave."); } catch (GoogleSheetsTranslation.RequestFailure error) { Assert.That(error.Status, Is.EqualTo(429)); }
                Assert.That(jobs.All(job => job.IsFaulted), Is.True);
                await Failure<GoogleSheetsTranslation.RequestFailure>(async () => await session.Translate("later", "en", "vi", CancellationToken.None));
                Assert.That(mock.reads, Is.EqualTo(0)); Assert.That(mock.writes, Is.Empty);
            } finally { await session.Dispose(); }
        }
        private async Task OAuthLoopbackValidatesStateAndPkceWithoutAccountState(string outcome) {
            Task<string> callback = null; NameValueCollection auth = null;
            var exchanges = 0; string saved = null;
            var client = new GoogleSheetsTranslation.Client {
                authTimeout = TimeSpan.FromSeconds(3), saveRefresh = value => saved = value,
                open = url => {
                    auth = Parse(new Uri(url).Query);
                    var state = outcome is "wrong-state" ? "invalid" : auth["state"];
                    var redirect = auth["redirect_uri"] + "?state=" + Uri.EscapeDataString(state) + (outcome is "denied" ? "&error=access_denied" : "&code=mock-code");
                    callback = Task.Run(async () => {
                        using var web = new WebClient();
                        try { return await web.DownloadStringTaskAsync(redirect); }
                        catch (WebException error) when (error.Response is HttpWebResponse response && response.StatusCode is HttpStatusCode.BadRequest) { return "rejected"; }
                    });
                },
                send = (_, _, body, _, contentType, _) => {
                    exchanges++; var form = Parse(body);
                    Assert.That(contentType, Is.EqualTo("application/x-www-form-urlencoded"));
                    Assert.That(form["code"], Is.EqualTo("mock-code"));
                    using var hash = System.Security.Cryptography.SHA256.Create();
                    var challenge = Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.ASCII.GetBytes(form["code_verifier"]))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                    Assert.That(auth["code_challenge_method"], Is.EqualTo("S256")); Assert.That(challenge, Is.EqualTo(auth["code_challenge"]));
                    Assert.That(auth["scope"], Is.EqualTo("https://www.googleapis.com/auth/drive.file"));
                    return Task.FromResult(new JObject { ["access_token"] = "mock-access", ["refresh_token"] = "mock-refresh" });
                }
            };
            if (outcome is "success") Assert.That(await GoogleSheetsTranslation.Authorize(client, CancellationToken.None), Is.EqualTo("mock-access"));
            else await Failure<InvalidOperationException>(async () => await GoogleSheetsTranslation.Authorize(client, CancellationToken.None));
            if (callback != null) await callback;
            Assert.That(exchanges, Is.EqualTo(outcome is "success" ? 1 : 0)); Assert.That(saved, Is.EqualTo(outcome is "success" ? "mock-refresh" : null));
        }
        private async Task OAuthTimeoutAndCancellationDoNotExchangeTokens() {
            var client = new GoogleSheetsTranslation.Client { authTimeout = TimeSpan.FromMilliseconds(30), open = _ => { }, send = (_, _, _, _, _, _) => throw new AssertionException("No token exchange is allowed.") };
            await Failure<TimeoutException>(async () => await GoogleSheetsTranslation.Authorize(client, CancellationToken.None));
            using var canceled = new CancellationTokenSource(); canceled.Cancel();
            await Failure<OperationCanceledException>(async () => await GoogleSheetsTranslation.Authorize(client, canceled.Token));
        }
        private static NameValueCollection Parse(string query) {
            var values = new NameValueCollection();
            foreach (var part in query.TrimStart('?').Split('&')) { var split = part.Split(new[] { '=' }, 2); values.Add(Uri.UnescapeDataString(split[0]), split.Length > 1 ? Uri.UnescapeDataString(split[1]) : ""); }
            return values;
        }
    }
}
using System;
using System.Collections;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using UnityEngine;

namespace SurgSim.Shell
{
    using MiniJson = SurgSim.Feedback.MiniJson; // inside the namespace: SurgSim has an internal MiniJson too

    /// <summary>
    /// C's score output for one attempt, exactly as the web app computed it (AGENTS.md section 3, Score output).
    /// Unity never computes or alters a number (rule 2.6): every field is read from the JSON and only formatted by
    /// the UI. A field the JSON does not carry stays null.
    /// </summary>
    public sealed class ScoreResult
    {
        /// <summary>True when a 2xx response with a JSON object arrived.</summary>
        public bool Ok;
        /// <summary>The last failed attempt could not reach the server at all (web app not running).</summary>
        public bool ConnectionError;
        /// <summary>Why the fetch failed (for the console), or null.</summary>
        public string Error;

        public string SessionId, TaskId, Mode;
        /// <summary>"metrics": numeric entries only, in the JSON's key order. A null or non-number value is skipped.</summary>
        public readonly List<KeyValuePair<string, double>> Metrics = new List<KeyValuePair<string, double>>();
        public int? Assists;
        public int? QuizAsked, QuizCorrect;
        /// <summary>"pass": true, false, or null (absent or JSON null: no published target).</summary>
        public bool? Pass;
        public readonly List<string> Feedback = new List<string>();
        public readonly List<string> Flags = new List<string>();
        /// <summary>The response body as received.</summary>
        public string Raw;

        public bool TryMetric(string key, out double value)
        {
            for (int i = 0; i < Metrics.Count; i++)
                if (Metrics[i].Key == key) { value = Metrics[i].Value; return true; }
            value = 0;
            return false;
        }
    }

    /// <summary>
    /// Fetches GET &lt;base&gt;/api/attempts/&lt;session_id&gt;/score (spec section 3.5) with System.Net.Http,
    /// polled from a coroutine so the main thread never blocks.
    /// Base URL: "-appUrl &lt;url&gt;" on the command line, else http://localhost:3000. A 404, any non-2xx answer,
    /// a body that is not a JSON object, or a connection error is retried every RetrySeconds until TimeoutSeconds
    /// have passed; then done(result) runs with Ok false. Run it with StartCoroutine:
    ///   StartCoroutine(ScoreClient.Fetch(sessionId, r => ...));
    /// It never computes a fallback number.
    /// </summary>
    public static class ScoreClient
    {
        public const string DefaultBaseUrl = "http://localhost:3000";
        public const float RetrySeconds = 1f;
        public const float TimeoutSeconds = 15f;
        public const int RequestTimeoutSeconds = 3;

        // System.Net.Http instead of UnityWebRequest: the UnityWebRequest module is not enabled in
        // Packages/manifest.json, and this needs no package change. One shared client, short timeout.
        static HttpClient _http;
        static HttpClient Http
        {
            get
            {
                if (_http == null)
                {
                    _http = new HttpClient { Timeout = TimeSpan.FromSeconds(RequestTimeoutSeconds) };
                    _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
                }
                return _http;
            }
        }

        /// <summary>"-appUrl" if given (trailing slash removed), else http://localhost:3000.</summary>
        public static string BaseUrl
        {
            get
            {
                string arg = RepoPaths.Arg("-appUrl");
                if (string.IsNullOrEmpty(arg) || arg.StartsWith("-", StringComparison.Ordinal)) return DefaultBaseUrl;
                return arg.TrimEnd('/');
            }
        }

        /// <summary>The web app's index page (no per-attempt route is confirmed yet).</summary>
        public static string ReportUrl { get { return BaseUrl + "/"; } }

        public static string ScoreUrl(string sessionId)
        {
            return BaseUrl + "/api/attempts/" + Uri.EscapeDataString(sessionId ?? "") + "/score";
        }

        /// <summary>Retries until a score arrives or timeoutS passes, then calls done exactly once.</summary>
        public static IEnumerator Fetch(string sessionId, Action<ScoreResult> done,
            float timeoutS = TimeoutSeconds, float retryS = RetrySeconds)
        {
            var result = new ScoreResult { SessionId = sessionId };
            if (string.IsNullOrEmpty(sessionId))
            {
                result.Error = "no session id";
                if (done != null) done(result);
                yield break;
            }

            string url = ScoreUrl(sessionId);
            float deadline = Time.unscaledTime + Mathf.Max(0f, timeoutS);
            while (true)
            {
                float started = Time.unscaledTime;
                Task<HttpResponseMessage> send = null;
                try { send = Http.GetAsync(url); }
                catch (Exception e) { result.ConnectionError = true; result.Error = "connection error: " + e.Message; }
                while (send != null && !send.IsCompleted) yield return null;

                if (send != null)
                {
                    if (send.IsFaulted || send.IsCanceled)
                    {
                        // No answer at all (refused, DNS, timeout): the web app is not running.
                        result.ConnectionError = true;
                        Exception e = send.Exception != null ? send.Exception.GetBaseException() : null;
                        result.Error = "connection error: " + (e != null ? e.Message : "timed out");
                    }
                    else
                    {
                        HttpResponseMessage resp = send.Result;
                        result.ConnectionError = false;
                        if (resp.IsSuccessStatusCode)
                        {
                            Task<string> read = resp.Content.ReadAsStringAsync();
                            while (!read.IsCompleted) yield return null;
                            string body = read.IsFaulted || read.IsCanceled ? null : read.Result;
                            resp.Dispose();
                            string err;
                            if (body != null && Parse(body, result, out err))
                            {
                                result.Ok = true;
                                result.Error = null;
                                if (done != null) done(result);
                                yield break;
                            }
                            result.Error = "bad score body";
                        }
                        else
                        {
                            // 404 until C has scored the file, or another HTTP error: the server is up.
                            result.Error = "HTTP " + (int)resp.StatusCode;
                            resp.Dispose();
                        }
                    }
                }

                if (Time.unscaledTime >= deadline) break;
                float wait = retryS - (Time.unscaledTime - started);
                float resumeAt = Time.unscaledTime + Mathf.Max(0f, wait);
                while (Time.unscaledTime < resumeAt) yield return null;
                if (Time.unscaledTime >= deadline) break;
            }

            Debug.LogWarning("[ScoreClient] no score for " + sessionId + " after " + timeoutS + " s (" + result.Error + ").");
            if (done != null) done(result);
        }

        /// <summary>Reads C's score object into result. False when the body is not a JSON object.</summary>
        public static bool Parse(string json, ScoreResult result, out string error)
        {
            error = null;
            result.Raw = json;
            object v;
            if (!MiniJson.TryParse(json, out v, out error)) return false;
            Dictionary<string, object> o = MiniJson.AsObject(v);
            if (o == null) { error = "not a JSON object"; return false; }

            string s = MiniJson.GetString(o, "session_id");
            if (!string.IsNullOrEmpty(s)) result.SessionId = s;
            result.TaskId = MiniJson.GetString(o, "task_id");
            result.Mode = MiniJson.GetString(o, "mode");

            result.Metrics.Clear();
            object mv;
            if (o.TryGetValue("metrics", out mv))
            {
                Dictionary<string, object> m = MiniJson.AsObject(mv);
                if (m != null)
                    foreach (KeyValuePair<string, object> kv in m)
                        if (kv.Value is double) result.Metrics.Add(new KeyValuePair<string, double>(kv.Key, (double)kv.Value));
            }

            double n;
            result.Assists = MiniJson.TryGetNumber(o, "assists", out n) ? (int?)(int)Math.Round(n) : null;

            result.QuizAsked = result.QuizCorrect = null;
            object qv;
            if (o.TryGetValue("quiz", out qv))
            {
                Dictionary<string, object> q = MiniJson.AsObject(qv);
                if (q != null)
                {
                    if (MiniJson.TryGetNumber(q, "asked", out n)) result.QuizAsked = (int)Math.Round(n);
                    if (MiniJson.TryGetNumber(q, "correct", out n)) result.QuizCorrect = (int)Math.Round(n);
                }
            }

            bool b;
            result.Pass = MiniJson.TryGetBool(o, "pass", out b) ? (bool?)b : null;

            Strings(o, "feedback", result.Feedback);
            Strings(o, "flags", result.Flags);
            return true;
        }

        static void Strings(Dictionary<string, object> o, string key, List<string> into)
        {
            into.Clear();
            object v;
            if (!o.TryGetValue(key, out v)) return;
            List<object> a = MiniJson.AsArray(v);
            if (a == null) return;
            for (int i = 0; i < a.Count; i++)
            {
                string s = a[i] as string;
                if (!string.IsNullOrEmpty(s)) into.Add(s);
            }
        }
    }
}

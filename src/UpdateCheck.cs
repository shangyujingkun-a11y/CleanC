// CleanC UpdateCheck.cs -- check the latest GitHub release without external dependencies.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace CleanC
{
    public class UpdateInfo
    {
        public string Tag = "";
        public string Name = "";
        public string Url = "";
        public string ZipUrl = "";
        public long ZipSize = 0;
        public string ZipDigest = "";
        public string Body = "";
        public string Error = "";
    }

    public static class UpdateChecker
    {
        public const string Repo = "shangyujingkun-a11y/CleanC";
        public const string ReleasesPage = "https://github.com/shangyujingkun-a11y/CleanC/releases/latest";

        public static void EnableTls()
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
            catch { }
        }

        private static HttpWebRequest MakeRequest(string url, string currentVersion)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            string ver = (currentVersion ?? "").Trim().TrimStart('v', 'V');
            req.UserAgent = "CleanC/" + (ver.Length > 0 ? ver : "unknown");
            req.Accept = "application/vnd.github+json";
            req.Timeout = 8000;
            req.ReadWriteTimeout = 8000;
            req.AllowAutoRedirect = true;
            return req;
        }

        private static string FetchText(HttpWebRequest req)
        {
            using (WebResponse resp = req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }

        public static UpdateInfo FetchLatest(string currentVersion)
        {
            EnableTls();
            UpdateInfo info = null;
            try { info = FetchFromApi(currentVersion); }
            catch { info = null; }
            if (info != null && !string.IsNullOrEmpty(info.Tag)) return info;
            try { info = FetchFromRedirect(currentVersion); }
            catch { info = null; }
            if (info != null && !string.IsNullOrEmpty(info.Tag)) return info;
            UpdateInfo err = new UpdateInfo();
            err.Error = "network";
            return err;
        }

        private static UpdateInfo FetchFromApi(string currentVersion)
        {
            string url = "https://api.github.com/repos/" + Repo + "/releases/latest";
            HttpWebRequest req = MakeRequest(url, currentVersion);
            string txt = FetchText(req);
            object parsed = Json.Parse(txt);
            Dictionary<string, object> d = parsed as Dictionary<string, object>;
            if (d == null) throw new InvalidDataException("bad api response");
            string tag = Json.Str(d, "tag_name", "").Trim();
            if (tag.Length == 0) throw new InvalidDataException("missing tag_name");
            UpdateInfo info = new UpdateInfo();
            info.Tag = tag;
            info.Name = Json.Str(d, "name", tag);
            info.Url = Json.Str(d, "html_url", "");
            if (info.Url.Length == 0) info.Url = "https://github.com/" + Repo + "/releases/tag/" + tag;
            info.Body = Json.Str(d, "body", "");
            string zip = "";
            string zipAny = "";
            long zipAnySize = 0;
            string zipAnyDigest = "";
            foreach (object a in Json.Arr(d, "assets"))
            {
                Dictionary<string, object> ad = a as Dictionary<string, object>;
                if (ad == null) continue;
                string nm = Json.Str(ad, "name", "");
                string dl = Json.Str(ad, "browser_download_url", "");
                if (nm.Length == 0 || dl.Length == 0) continue;
                if (nm.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    long sz = (long)Json.Num(ad, "size", 0);
                    string dg = Json.Str(ad, "digest", "");
                    if (zipAny.Length == 0) { zipAny = dl; zipAnySize = sz; zipAnyDigest = dg; }
                    if (nm.StartsWith("CleanC-", StringComparison.OrdinalIgnoreCase) && nm.EndsWith("-dist.zip", StringComparison.OrdinalIgnoreCase))
                    {
                        zip = dl;
                        info.ZipSize = sz;
                        info.ZipDigest = dg;
                    }
                }
            }
            if (zip.Length == 0)
            {
                zip = zipAny;
                info.ZipSize = zipAnySize;
                info.ZipDigest = zipAnyDigest;
            }
            if (zip.Length == 0) zip = "https://github.com/" + Repo + "/releases/download/" + tag + "/CleanC-" + tag + "-dist.zip";
            info.ZipUrl = zip;
            return info;
        }

        private static UpdateInfo FetchFromRedirect(string currentVersion)
        {
            string url = "https://github.com/" + Repo + "/releases/latest";
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            string ver = (currentVersion ?? "").Trim().TrimStart('v', 'V');
            req.UserAgent = "Mozilla/5.0 CleanC/" + (ver.Length > 0 ? ver : "unknown");
            req.AllowAutoRedirect = false;
            req.Timeout = 8000;
            req.ReadWriteTimeout = 8000;
            string loc = "";
            try
            {
                using (WebResponse resp = req.GetResponse())
                {
                    loc = resp.Headers["Location"] ?? "";
                }
            }
            catch (WebException ex)
            {
                HttpWebResponse hr = ex.Response as HttpWebResponse;
                if (hr == null) throw;
                int code = (int)hr.StatusCode;
                loc = hr.Headers["Location"] ?? "";
                hr.Close();
                if (code < 300 || code >= 400) throw;
            }
            int idx = loc.IndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) throw new InvalidDataException("no release tag in redirect");
            string tag = loc.Substring(idx + "/releases/tag/".Length).Trim('/');
            int cut = tag.IndexOfAny(new char[] { '?', '#' });
            if (cut >= 0) tag = tag.Substring(0, cut);
            if (tag.Length == 0) throw new InvalidDataException("empty tag");
            UpdateInfo info = new UpdateInfo();
            info.Tag = tag;
            info.Name = tag;
            info.Url = loc.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? loc : ("https://github.com" + loc);
            info.ZipUrl = "https://github.com/" + Repo + "/releases/download/" + tag + "/CleanC-" + tag + "-dist.zip";
            return info;
        }

        public static bool IsNewer(string latestTag, string currentVersion)
        {
            int[] a = ParseVersion(latestTag);
            int[] b = ParseVersion(currentVersion);
            if (a == null || b == null) return false;
            int n = Math.Max(a.Length, b.Length);
            for (int i = 0; i < n; i++)
            {
                int av = i < a.Length ? a[i] : 0;
                int bv = i < b.Length ? b[i] : 0;
                if (av > bv) return true;
                if (av < bv) return false;
            }
            return false;
        }

        private static int[] ParseVersion(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            Match m = Regex.Match(s.Trim(), @"(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:\.(\d+))?");
            if (!m.Success) return null;
            List<int> nums = new List<int>();
            for (int i = 1; i <= 4; i++)
            {
                if (!m.Groups[i].Success) break;
                int v;
                if (!int.TryParse(m.Groups[i].Value, out v)) return null;
                nums.Add(v);
            }
            return nums.ToArray();
        }
    }
}

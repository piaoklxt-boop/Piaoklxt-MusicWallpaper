using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace QQMusicWallpaper;

internal static class NetEaseCoverPalette
{
    private sealed class Entry
    {
        internal ThemeSample Sample;
        internal DateTime Retry;
    }

    private static readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>();
    private static readonly Regex coverPath = new Regex(@"^/[A-Za-z0-9_=-]{8,96}/[0-9]{5,24}\.(?:jpg|jpeg|png|webp)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static Uri CoverUri(string source)
    {
        if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || !uri.IsDefaultPort ||
            uri.UserInfo.Length != 0 || (uri.Scheme != "https" && uri.Scheme != "http") ||
            !Regex.IsMatch(uri.Host, @"^p[0-9]+\.music\.126\.net$", RegexOptions.CultureInvariant) ||
            !coverPath.IsMatch(uri.AbsolutePath)) return null;
        return new Uri("https://" + uri.Host + uri.AbsolutePath);
    }

    internal static ThemeSample FromHeader(string header, bool domain)
    {
        if (string.IsNullOrEmpty(header) || header.Length > 2048) return null;
        Color right = Color.Empty, left = Color.Empty;
        foreach (string field in header.Split('|'))
        {
            if (!field.StartsWith("R:", StringComparison.Ordinal) && !field.StartsWith("L:", StringComparison.Ordinal)) continue;
            var colors = field.Substring(2).Split(';');
            if (colors.Length != 2) return null;
            string hex = colors[domain ? 0 : 1];
            if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb)) return null;
            var color = Color.FromArgb(255, Color.FromArgb(rgb));
            if (field[0] == 'R') { if (!right.IsEmpty) return null; right = color; }
            else { if (!left.IsEmpty) return null; left = color; }
        }
        return left.IsEmpty || right.IsEmpty ? null : new ThemeSample(right, right.GetBrightness(), left);
    }

    // Called by the theme sampling worker. Fetch metadata for the exact cover bound to the native lyrics UI.
    internal static ThemeSample Read(Uri cover, bool domain)
    {
        if (cover == null || CoverUri(cover.AbsoluteUri) != cover) return null;
        string key = cover.AbsoluteUri + (domain ? "?xnos=1&imageView&enlarge=1&type=jpg&quality=95&thumbnail=720y720" :
            "?xnos=1&imageView&enlarge=1&type=jpg&quality=95&thumbnail=512y512");
        lock (cache)
        {
            if (cache.TryGetValue(key, out var cached) && DateTime.UtcNow < cached.Retry) return cached.Sample;
        }
        ThemeSample sample = null;
        try
        {
            var request = (HttpWebRequest)WebRequest.Create(key);
            request.Method = "HEAD";
            request.AllowAutoRedirect = false;
            request.Timeout = request.ReadWriteTimeout = 2500;
            using (var response = (HttpWebResponse)request.GetResponse())
                if (response.StatusCode == HttpStatusCode.OK) sample = FromHeader(response.Headers["X-Nos-Meta-N-M-Cl"], domain);
        }
        catch (WebException) { }
        lock (cache)
        {
            if (cache.Count >= 48 && !cache.ContainsKey(key)) cache.Clear();
            cache[key] = new Entry { Sample = sample, Retry = DateTime.UtcNow.AddSeconds(sample == null ? 60 : 86400) };
        }
        return sample;
    }
}

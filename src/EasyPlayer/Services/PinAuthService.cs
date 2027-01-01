using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using EasyPlayer.Models;

namespace EasyPlayer.Services;

public sealed class PinAuthService
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _tokens = new();

    public static bool IsLoopback(HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress;
        if (ip == null)
            return false;

        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();

        return IPAddress.IsLoopback(ip);
    }

    public bool IsAuthorized(HttpContext context, AppConfig config)
    {
        if (!config.PinEnabled || IsLoopback(context))
            return true;

        string? token = ExtractToken(context);
        if (string.IsNullOrWhiteSpace(token))
            return false;

        return _tokens.ContainsKey(token);
    }

    public string? VerifyPinAndIssueToken(string? pin, AppConfig config)
    {
        if (!config.PinEnabled)
            return CreateToken();

        if (string.Equals(pin?.Trim(), config.PinCode, StringComparison.Ordinal))
            return CreateToken();

        return null;
    }

    public void ClearAllTokens()
    {
        _tokens.Clear();
    }

    private string CreateToken()
    {
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        _tokens[token] = DateTimeOffset.UtcNow;
        return token;
    }

    private static string? ExtractToken(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue("X-EasyPlayer-Token", out var headerVal))
        {
            string v = headerVal.ToString().Trim();
            if (!string.IsNullOrEmpty(v)) return v;
        }

        if (context.Request.Cookies.TryGetValue("ep_token", out var cookieVal) && !string.IsNullOrWhiteSpace(cookieVal))
        {
            return cookieVal.Trim();
        }

        if (context.Request.Query.TryGetValue("token", out var queryVal))
        {
            string v = queryVal.ToString().Trim();
            if (!string.IsNullOrEmpty(v)) return v;
        }

        return null;
    }
}

using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Amazon.Runtime;
using Catalog.Application.DTOs;
using Catalog.Application.Interfaces;
using Catalog.Domain.Entities;
using Catalog.Domain.Enums;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Catalog.Infrastructure.Search;

public class OpenSearchGameSearchService : IGameSearchService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<OpenSearchGameSearchService> _logger;
    private readonly string _endpoint;
    private readonly string _indexName;
    private readonly string _region;
    private bool _indexInitialized;

    public OpenSearchGameSearchService(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<OpenSearchGameSearchService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;

        var rawEndpoint = configuration["OpenSearch:Endpoint"]?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(rawEndpoint) && !rawEndpoint.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            rawEndpoint = $"https://{rawEndpoint}";
        }
        _endpoint = rawEndpoint.TrimEnd('/');
        _indexName = configuration["OpenSearch:IndexName"] ?? "games";
        _region = configuration["AWS:Region"]
            ?? Environment.GetEnvironmentVariable("AWS_REGION")
            ?? "us-east-2";
    }

    public async Task IndexGameAsync(Game game, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_endpoint))
        {
            _logger.LogWarning("OpenSearch:Endpoint is not configured; skipping index for game {GameId}.", game.Id);
            return;
        }

        await EnsureIndexExistsAsync(cancellationToken);

        var doc = new
        {
            id = game.Id,
            title = game.Title,
            description = game.Description,
            price = game.Price,
            genre = game.Genre.ToString(),
            developer = game.Developer,
            releaseDate = game.ReleaseDate,
            isActive = game.IsActive
        };

        var json = JsonSerializer.Serialize(doc);
        var uri = $"{_endpoint}/{_indexName}/_doc/{game.Id}?refresh=true";

        using var response = await SendSignedAsync(HttpMethod.Put, uri, json, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("OpenSearch index failed ({Status}): {Body}", response.StatusCode, body);
        }
    }

    public async Task DeleteGameAsync(Guid gameId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_endpoint)) return;

        var uri = $"{_endpoint}/{_indexName}/_doc/{gameId}?refresh=true";
        using var response = await SendSignedAsync(HttpMethod.Delete, uri, null, cancellationToken);
        if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.NotFound)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError("OpenSearch delete failed ({Status}): {Body}", response.StatusCode, body);
        }
    }

    public async Task<GameSearchResponse> SearchAsync(string query, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        if (string.IsNullOrEmpty(_endpoint))
        {
            _logger.LogWarning("OpenSearch:Endpoint is not configured; returning empty search results.");
            return new GameSearchResponse(query ?? string.Empty, 0, sw.ElapsedMilliseconds, Array.Empty<GameSearchHit>());
        }

        await EnsureIndexExistsAsync(cancellationToken);

        var from = (page - 1) * pageSize;
        object searchBody;

        if (string.IsNullOrWhiteSpace(query))
        {
            searchBody = new
            {
                from,
                size = pageSize,
                query = new
                {
                    term = new { isActive = true }
                },
                sort = new object[]
                {
                    new { _score = new { order = "desc" } }
                }
            };
        }
        else
        {
            searchBody = new
            {
                from,
                size = pageSize,
                query = new
                {
                    @bool = new
                    {
                        must = new object[]
                        {
                            new
                            {
                                multi_match = new
                                {
                                    query = query.Trim(),
                                    fields = new[] { "title^3", "developer^2", "genre^1.5", "description" },
                                    fuzziness = "AUTO",
                                    prefix_length = 1,
                                    @operator = "or"
                                }
                            }
                        },
                        filter = new object[]
                        {
                            new { term = new { isActive = true } }
                        }
                    }
                },
                sort = new object[]
                {
                    new { _score = new { order = "desc" } }
                }
            };
        }

        var json = JsonSerializer.Serialize(searchBody);
        var uri = $"{_endpoint}/{_indexName}/_search";

        using var response = await SendSignedAsync(HttpMethod.Post, uri, json, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("OpenSearch query failed ({Status}): {Body}", response.StatusCode, body);
            throw new InvalidOperationException($"OpenSearch query failed with status {(int)response.StatusCode}.");
        }

        using var doc = JsonDocument.Parse(body);
        var hitsRoot = doc.RootElement.GetProperty("hits");
        var totalHits = hitsRoot.GetProperty("total").GetProperty("value").GetInt64();
        var items = new List<GameSearchHit>();

        foreach (var hit in hitsRoot.GetProperty("hits").EnumerateArray())
        {
            var score = hit.TryGetProperty("_score", out var s) && s.ValueKind == JsonValueKind.Number
                ? s.GetDouble()
                : 0.0;
            var src = hit.GetProperty("_source");

            var genreStr = src.TryGetProperty("genre", out var g) ? g.GetString() : null;
            var genre = Enum.TryParse<GameGenre>(genreStr, true, out var parsedGenre)
                ? parsedGenre
                : GameGenre.Other;

            items.Add(new GameSearchHit(
                Id: Guid.Parse(src.GetProperty("id").GetString()!),
                Title: src.GetProperty("title").GetString() ?? string.Empty,
                Description: src.TryGetProperty("description", out var d) ? d.GetString() ?? string.Empty : string.Empty,
                Price: src.TryGetProperty("price", out var p) ? p.GetDecimal() : 0m,
                Genre: genre,
                Developer: src.TryGetProperty("developer", out var dev) ? dev.GetString() ?? string.Empty : string.Empty,
                ReleaseDate: src.TryGetProperty("releaseDate", out var rd) ? rd.GetDateTime() : DateTime.MinValue,
                IsActive: !src.TryGetProperty("isActive", out var act) || act.GetBoolean(),
                Score: Math.Round(score, 4)));
        }

        sw.Stop();
        return new GameSearchResponse(query ?? string.Empty, totalHits, sw.ElapsedMilliseconds, items);
    }

    private async Task EnsureIndexExistsAsync(CancellationToken cancellationToken)
    {
        if (_indexInitialized) return;

        var uri = $"{_endpoint}/{_indexName}";
        using var headResp = await SendSignedAsync(HttpMethod.Head, uri, null, cancellationToken);
        if (headResp.IsSuccessStatusCode)
        {
            _indexInitialized = true;
            return;
        }

        var mapping = new
        {
            mappings = new
            {
                properties = new
                {
                    id = new { type = "keyword" },
                    title = new { type = "text" },
                    description = new { type = "text" },
                    developer = new { type = "text" },
                    genre = new { type = "text" },
                    price = new { type = "double" },
                    releaseDate = new { type = "date" },
                    isActive = new { type = "boolean" }
                }
            }
        };

        using var createResp = await SendSignedAsync(HttpMethod.Put, uri, JsonSerializer.Serialize(mapping), cancellationToken);
        if (createResp.IsSuccessStatusCode || createResp.StatusCode == System.Net.HttpStatusCode.BadRequest)
        {
            _indexInitialized = true;
        }
    }

    private async Task<HttpResponseMessage> SendSignedAsync(
        HttpMethod method,
        string url,
        string? jsonBody,
        CancellationToken cancellationToken)
    {
        var uri = new Uri(url);
        var payload = jsonBody ?? string.Empty;
        var payloadHash = Sha256Hex(payload);

        var request = new HttpRequestMessage(method, uri);
        if (jsonBody is not null)
        {
            request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        }

        var credentials = await FallbackCredentialsFactory.GetCredentials().GetCredentialsAsync();
        var now = DateTime.UtcNow;
        var amzDate = now.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
        var dateStamp = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        const string service = "es";

        request.Headers.Host = uri.Host;
        request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        request.Headers.TryAddWithoutValidation("x-amz-content-sha256", payloadHash);

        var headerMap = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["host"] = uri.Host,
            ["x-amz-content-sha256"] = payloadHash,
            ["x-amz-date"] = amzDate
        };

        if (!string.IsNullOrEmpty(credentials.Token))
        {
            request.Headers.TryAddWithoutValidation("x-amz-security-token", credentials.Token);
            headerMap["x-amz-security-token"] = credentials.Token;
        }

        var canonicalHeaders = string.Concat(headerMap.Select(kv => $"{kv.Key}:{kv.Value}\n"));
        var signedHeaders = string.Join(";", headerMap.Keys);
        var canonicalQuery = CanonicalizeQueryString(uri.Query);
        var canonicalRequest = $"{method.Method}\n{uri.AbsolutePath}\n{canonicalQuery}\n{canonicalHeaders}\n{signedHeaders}\n{payloadHash}";

        var credentialScope = $"{dateStamp}/{_region}/{service}/aws4_request";
        var stringToSign = $"AWS4-HMAC-SHA256\n{amzDate}\n{credentialScope}\n{Sha256Hex(canonicalRequest)}";

        var signingKey = GetSignatureKey(credentials.SecretKey, dateStamp, _region, service);
        var signature = BitConverter.ToString(HmacSha256(signingKey, stringToSign)).Replace("-", "").ToLowerInvariant();

        var authHeader = $"AWS4-HMAC-SHA256 Credential={credentials.AccessKey}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}";
        request.Headers.TryAddWithoutValidation("Authorization", authHeader);

        return await _httpClient.SendAsync(request, cancellationToken);
    }

    private static string CanonicalizeQueryString(string query)
    {
        if (string.IsNullOrEmpty(query)) return string.Empty;
        var trimmed = query.TrimStart('?');
        if (string.IsNullOrEmpty(trimmed)) return string.Empty;

        var parts = trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p =>
            {
                var idx = p.IndexOf('=');
                var k = idx >= 0 ? p[..idx] : p;
                var v = idx >= 0 ? p[(idx + 1)..] : string.Empty;
                return (Key: Uri.EscapeDataString(Uri.UnescapeDataString(k)), Value: Uri.EscapeDataString(Uri.UnescapeDataString(v)));
            })
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .ThenBy(p => p.Value, StringComparer.Ordinal)
            .Select(p => $"{p.Key}={p.Value}");

        return string.Join("&", parts);
    }

    private static string Sha256Hex(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    }

    private static byte[] HmacSha256(byte[] key, string data)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
    }

    private static byte[] GetSignatureKey(string secretKey, string dateStamp, string region, string service)
    {
        var kDate = HmacSha256(Encoding.UTF8.GetBytes("AWS4" + secretKey), dateStamp);
        var kRegion = HmacSha256(kDate, region);
        var kService = HmacSha256(kRegion, service);
        return HmacSha256(kService, "aws4_request");
    }
}

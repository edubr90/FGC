using System.Text.Json;
using Amazon;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;

namespace UsersAPI.Configuration;

public static class AwsSecretsLoader
{
    public static void LoadAwsSecrets(ConfigurationManager configuration)
    {
        var dbSecretArn = configuration["AWS:Secrets:DatabaseSecretArn"];
        var jwtSecretArn = configuration["AWS:Secrets:JwtSecretArn"];
        var redisSecretArn = configuration["AWS:Secrets:RedisSecretArn"];
        var bootstrapAdminSecretArn = configuration["AWS:Secrets:BootstrapAdminSecretArn"];

        if (string.IsNullOrWhiteSpace(dbSecretArn)
            && string.IsNullOrWhiteSpace(jwtSecretArn)
            && string.IsNullOrWhiteSpace(redisSecretArn)
            && string.IsNullOrWhiteSpace(bootstrapAdminSecretArn))
        {
            return;
        }

        var regionName = configuration["AWS:Region"]
            ?? Environment.GetEnvironmentVariable("AWS_REGION")
            ?? "us-east-2";

        using var client = new AmazonSecretsManagerClient(RegionEndpoint.GetBySystemName(regionName));
        var overrides = new Dictionary<string, string?>();

        if (!string.IsNullOrWhiteSpace(dbSecretArn))
        {
            var json = GetSecretJson(client, dbSecretArn);
            var connStr = GetProp(json, "connectionString");
            var hasMissingCert = !string.IsNullOrWhiteSpace(connStr)
                && connStr.Contains("Root Certificate=", StringComparison.OrdinalIgnoreCase)
                && !File.Exists("/etc/fcg/certs/rds-ca.pem");

            if (string.IsNullOrWhiteSpace(connStr) || hasMissingCert)
            {
                var host = GetProp(json, "host");
                var port = GetProp(json, "port") ?? "5432";
                var db = GetProp(json, "database");
                var user = GetProp(json, "username");
                var pass = GetProp(json, "password");
                connStr = $"Host={host};Port={port};Database={db};Username={user};Password={pass};SSL Mode=Require;Trust Server Certificate=true";
            }
            overrides["ConnectionStrings:DefaultConnection"] = connStr;
        }

        if (!string.IsNullOrWhiteSpace(jwtSecretArn))
        {
            var json = GetSecretJson(client, jwtSecretArn);
            var signingKey = GetProp(json, "signingKey") ?? GetProp(json, "secretKey");
            var issuer = GetProp(json, "issuer");
            var audience = GetProp(json, "audience");

            if (!string.IsNullOrWhiteSpace(signingKey)) overrides["JwtSettings:SecretKey"] = signingKey;
            if (!string.IsNullOrWhiteSpace(issuer)) overrides["JwtSettings:Issuer"] = issuer;
            if (!string.IsNullOrWhiteSpace(audience)) overrides["JwtSettings:Audience"] = audience;
        }

        if (!string.IsNullOrWhiteSpace(redisSecretArn))
        {
            var json = GetSecretJson(client, redisSecretArn);
            var connStr = GetProp(json, "connectionString");
            if (string.IsNullOrWhiteSpace(connStr))
            {
                var host = GetProp(json, "host");
                var port = GetProp(json, "port") ?? "6379";
                var pass = GetProp(json, "password");
                connStr = $"{host}:{port},password={pass},ssl=True,abortConnect=False";
            }
            else if (!connStr.Contains("abortConnect", StringComparison.OrdinalIgnoreCase))
            {
                connStr += ",abortConnect=False";
            }
            overrides["Redis:ConnectionString"] = connStr;
        }

        if (!string.IsNullOrWhiteSpace(bootstrapAdminSecretArn))
        {
            var json = GetSecretJson(client, bootstrapAdminSecretArn);
            var email = GetProp(json, "email");
            var password = GetProp(json, "password");
            if (!string.IsNullOrWhiteSpace(email)) overrides["BootstrapAdmin:Email"] = email;
            if (!string.IsNullOrWhiteSpace(password)) overrides["BootstrapAdmin:Password"] = password;
        }

        if (overrides.Count > 0)
        {
            configuration.AddInMemoryCollection(overrides);
        }
    }

    private static JsonElement GetSecretJson(IAmazonSecretsManager client, string secretId)
    {
        var response = client.GetSecretValueAsync(new GetSecretValueRequest { SecretId = secretId })
            .GetAwaiter()
            .GetResult();
        using var doc = JsonDocument.Parse(response.SecretString);
        return doc.RootElement.Clone();
    }

    private static string? GetProp(JsonElement element, string name)
    {
        if (element.TryGetProperty(name, out var prop))
        {
            return prop.ValueKind == JsonValueKind.String ? prop.GetString() : prop.GetRawText();
        }
        return null;
    }
}

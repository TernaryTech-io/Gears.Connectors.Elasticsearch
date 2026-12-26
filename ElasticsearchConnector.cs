using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Gears.Connectors;
using Gears.Connectors.Elasticsearch;

[assembly: GearsConnector("Elasticsearch", Key = ElasticsearchConnector.Key, Icon = "search",
    Description = "An Elasticsearch cluster, or an Elastic Cloud deployment, as an environment's search engine: ranked, typo-tolerant search of its records and files.",
    DocsUrl = "https://www.elastic.co/docs/reference/elasticsearch")]

namespace Gears.Connectors.Elasticsearch;

/// <summary>The Elasticsearch connector's names, and the versions it works with.</summary>
public static class ElasticsearchConnector
{
    /// <summary>The connector's key.</summary>
    public const string Key = "elasticsearch";

    /// <summary>The credential shape's key.</summary>
    public const string Credential = "elasticsearch";

    /// <summary>The search engine kind's key: what Index for search's Engine names.</summary>
    public const string EngineKind = "Elasticsearch";

    /// <summary>The oldest version it works with (Search-Plan decision 9): 9.x on; 8.x is left out.</summary>
    public static readonly Version Oldest = new(9, 0);

    /// <summary>
    /// The address an Elastic Cloud id names: <c>{name}:{base64 of host$elasticsearch-id$kibana-id}</c>
    /// is <c>https://{elasticsearch-id}.{host}</c>, on the port in the host (or the id), 443 when none.
    /// </summary>
    /// <exception cref="GearsException">It isn't a Cloud id.</exception>
    public static Uri CloudAddress(string cloudId)
    {
        var at = cloudId.Trim().LastIndexOf(':');
        var encoded = at < 0 ? cloudId.Trim() : cloudId.Trim()[(at + 1)..];
        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(Convert.FromBase64String(encoded.PadRight(encoded.Length + (4 - encoded.Length % 4) % 4, '=')));
        }
        catch (FormatException)
        {
            throw new GearsException(GearsError.Validation, "That isn't an Elastic Cloud id: copy it from the deployment's page in Elastic Cloud.");
        }
        var parts = decoded.Split('$');
        if (parts.Length < 2 || parts[0].Length == 0 || parts[1].Length == 0)
            throw new GearsException(GearsError.Validation, "That isn't an Elastic Cloud id: copy it from the deployment's page in Elastic Cloud.");
        var (host, port) = HostAndPort(parts[0], 443);
        var (id, own) = HostAndPort(parts[1], port);
        return new UriBuilder(Uri.UriSchemeHttps, $"{id}.{host}", own).Uri;
    }

    private static (string Host, int Port) HostAndPort(string text, int port)
    {
        var colon = text.LastIndexOf(':');
        return colon > 0 && int.TryParse(text[(colon + 1)..], out var p) ? (text[..colon], p) : (text, port);
    }

    /// <summary>
    /// An API key's <c>Authorization</c> value: the encoded key as Elasticsearch and Kibana give it,
    /// or <c>id:key</c>, which is encoded here.
    /// </summary>
    public static string ApiKeyValue(string key)
    {
        var trimmed = key.Trim();
        return trimmed.Contains(':') ? Convert.ToBase64String(Encoding.UTF8.GetBytes(trimmed)) : trimmed;
    }
}

/// <summary>Where an Elasticsearch cluster is, and how to sign in to it.</summary>
[CredentialShape(ElasticsearchConnector.Credential, "Elasticsearch",
    Description = "An Elasticsearch cluster's address or an Elastic Cloud id, with an API key, or a user and password (neither for one on this machine without security).")]
public sealed class ElasticsearchCredentials
{
    /// <summary>The cluster's address; empty when a Cloud id names it.</summary>
    [Display(Name = "Address", Description = "https://search.example.com:9200; http://localhost:9200 for one on this machine. Empty with a Cloud id.")]
    public string Url { get; set; } = "";

    /// <summary>An Elastic Cloud deployment's id, in place of the address.</summary>
    [Display(Name = "Cloud id", Description = "An Elastic Cloud deployment's id (on its page in Elastic Cloud), in place of the address.")]
    public string CloudId { get; set; } = "";

    /// <summary>An API key: encoded, as Elasticsearch gives it, or <c>id:key</c>.</summary>
    [Display(Name = "API key", Description = "The encoded key Elasticsearch or Kibana gives, or id:key. In place of a user and password."), CredentialField(Secret = true)]
    public string ApiKey { get; set; } = "";

    /// <summary>The user, with no API key; empty for a cluster without security.</summary>
    [Display(Name = "User", Description = "A user, with no API key. Empty for a cluster without security.")]
    public string Username { get; set; } = "";

    /// <summary>The user's password.</summary>
    [Display(Name = "Password"), CredentialField(Secret = true)]
    public string Password { get; set; } = "";
}

/// <summary>Elasticsearch's dialect of the engines' shared REST calls: an object of text values is <c>flattened</c>.</summary>
public sealed class ElasticsearchEngine(HttpClient http) : RestSearchEngine(http)
{
    /// <inheritdoc/>
    protected override string EngineName => "Elasticsearch";

    /// <inheritdoc/>
    protected override string FlattenedType => "flattened";

    /// <summary>
    /// No: <c>wildcard</c> and <c>regexp</c> aren't taken on a <c>flattened</c> key, and
    /// <c>query_string</c>'s wildcards there match case as typed (checked on 9.6.0, 2026-12-24).
    /// </summary>
    public override bool PatternsInFlattened => false;

    /// <summary>
    /// A client for the credentials: their address (or their Cloud id's), an API key or basic
    /// sign-in, Gears' retries and logging.
    /// </summary>
    /// <exception cref="GearsException">There's no address, it isn't one, or it isn't allowed.</exception>
    public static ElasticsearchEngine For(ElasticsearchCredentials credentials, IServiceProvider services, HttpMessageHandler? inner = null)
    {
        Uri? address;
        if (!string.IsNullOrWhiteSpace(credentials.CloudId))
            address = ElasticsearchConnector.CloudAddress(credentials.CloudId);
        else if (string.IsNullOrWhiteSpace(credentials.Url))
            throw new GearsException(GearsError.Validation, "Name the cluster: its address, or an Elastic Cloud id.");
        else if (!Uri.TryCreate(credentials.Url.Trim(), UriKind.Absolute, out address))
            throw new GearsException(GearsError.Validation, $"{credentials.Url} isn't an address: https://search.example.com:9200.");
        if (!SearchEngineAddresses.Allowed(address, out var why))
            throw new GearsException(GearsError.Validation, why!);
        AuthenticationHeaderValue? auth = !string.IsNullOrWhiteSpace(credentials.ApiKey)
            ? new AuthenticationHeaderValue("ApiKey", ElasticsearchConnector.ApiKeyValue(credentials.ApiKey))
            : !string.IsNullOrEmpty(credentials.Username)
                ? new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.Username}:{credentials.Password}")))
                : null;
        var http = ConnectorHttp.Create(auth is null ? null : (request, _) => { request.Headers.Authorization = auth; return ValueTask.CompletedTask; },
            new ConnectorHttpOptions { BaseAddress = new Uri(address.GetLeftPart(UriPartial.Authority)), Timeout = TimeSpan.FromSeconds(30), MaxAttempts = 3 },
            services.GetService<ILoggerFactory>()?.CreateLogger<ElasticsearchEngine>(), inner);
        return new ElasticsearchEngine(http);
    }
}

/// <summary>The Search capability: Elasticsearch as a search engine, for its credential.</summary>
public sealed class ElasticsearchCapability : SearchCapability<NoSearchSettings, ElasticsearchCredentials>
{
    /// <inheritdoc/>
    public override string Kind => ElasticsearchConnector.EngineKind;

    /// <inheritdoc/>
    public override string Name => "Elasticsearch";

    /// <inheritdoc/>
    public override string? Description => "An Elasticsearch cluster or Elastic Cloud deployment, 9.x.";

    /// <inheritdoc/>
    protected override ISearchEngine Create(NoSearchSettings settings, ElasticsearchCredentials credentials, IServiceProvider services)
        => ElasticsearchEngine.For(credentials, services);
}

/// <summary>
/// A credential's Test: the cluster answers, signed in, as Elasticsearch (not OpenSearch, nor
/// Serverless), at a version Gears works with, and lets the key or user list its indexes.
/// </summary>
public sealed class ElasticsearchCredentialTest : ICredentialTest<ElasticsearchCredentials>
{
    /// <inheritdoc/>
    public async Task<CredentialTestResult> TestAsync(ElasticsearchCredentials credentials, IServiceProvider services, CancellationToken token)
    {
        var where = string.IsNullOrWhiteSpace(credentials.CloudId) ? credentials.Url : "The Cloud deployment";
        try
        {
            var engine = ElasticsearchEngine.For(credentials, services);
            var root = await engine.RootAsync(token);
            return Checked(root, where) ?? await ListedAsync(engine, root, token);
        }
        catch (GearsException e)
        {
            return CredentialTestResult.Failure(e.Message);
        }
        catch (HttpRequestException e)
        {
            return CredentialTestResult.Failure(e.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
                ? $"Elasticsearch refused the {(string.IsNullOrWhiteSpace(credentials.ApiKey) ? "user and password" : "API key")}."
                : $"Elasticsearch couldn't be reached: {e.Message}");
        }
    }

    /// <summary>Why the root isn't one Gears works with; null when it is.</summary>
    public static CredentialTestResult? Checked(SearchEngineRoot root, string where)
    {
        if (string.Equals(root.Distribution, "opensearch", StringComparison.OrdinalIgnoreCase))
            return CredentialTestResult.Failure($"{where} is OpenSearch {root.Version}, not Elasticsearch: use an OpenSearch credential.");
        if (root.Version is null || !string.Equals(root.Product, "Elasticsearch", StringComparison.OrdinalIgnoreCase))
            return CredentialTestResult.Failure($"{where} answered, but not as Elasticsearch does.");
        if (string.Equals(root.Flavor, "serverless", StringComparison.OrdinalIgnoreCase))
            return CredentialTestResult.Failure("It's Elasticsearch Serverless, which Gears doesn't work with yet: use a hosted deployment or your own cluster.");
        if (root.Version < ElasticsearchConnector.Oldest)
            return CredentialTestResult.Failure($"It's Elasticsearch {root.Version}: Gears works with 9.x.");
        return null;
    }

    private static async Task<CredentialTestResult> ListedAsync(ElasticsearchEngine engine, SearchEngineRoot root, CancellationToken token)
    {
        await engine.IndexesAsync("gears", token);
        return CredentialTestResult.Success($"Signed in to Elasticsearch {root.Version}.");
    }
}

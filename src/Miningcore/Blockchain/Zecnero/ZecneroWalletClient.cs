using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Miningcore.Configuration;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Miningcore.Blockchain.Zecnero;

/// <summary>What the wallet service answered.</summary>
public class ZecneroWalletResponse
{
    /// <summary>The result, when the call succeeded.</summary>
    public JToken Result { get; init; }

    /// <summary>
    /// The wallet's error kind (NotSynced, InsufficientFunds, Refused,
    /// ShieldedOnly, OrchardOnly, TooLarge, ...), when it refused the call.
    /// A refusal is conclusive: nothing was sent.
    /// </summary>
    public string ErrorKind { get; init; }

    public string ErrorMessage { get; init; }

    public bool IsSuccess => ErrorKind == null;
}

/// <summary>
/// A call whose outcome is not known: the service could not be reached, or
/// answered something that is not a JSON-RPC reply. A send or a shield in
/// that state must be repeated under the same request id, never a new one.
/// </summary>
public class ZecneroWalletUnknownOutcomeException : Exception
{
    public ZecneroWalletUnknownOutcomeException(string message, Exception inner = null) : base(message, inner)
    {
    }
}

/// <summary>
/// Client of `zecnero-wallet serve`: JSON-RPC 2.0 over HTTP, one request per
/// connection, named parameters, a bearer token on every request.
/// </summary>
public class ZecneroWalletClient
{
    public ZecneroWalletClient(DaemonEndpointConfig endpoint, HttpMessageHandler handler = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        if(string.IsNullOrWhiteSpace(endpoint.Password))
            throw new InvalidDataException("The wallet daemon needs the service's token as its password");

        uri = new UriBuilder(endpoint.Ssl ? "https" : "http", endpoint.Host, endpoint.Port).Uri;
        token = endpoint.Password.Trim();

        http = handler != null ? new HttpClient(handler) : new HttpClient(new SocketsHttpHandler
        {
            // The service closes every connection after its answer.
            PooledConnectionLifetime = TimeSpan.Zero,
            UseProxy = false,
            AllowAutoRedirect = false,
        });

        // Building an Orchard transaction is local to the wallet and takes
        // seconds per payment batch.
        http.Timeout = TimeSpan.FromMinutes(5);
    }

    private readonly Uri uri;
    private readonly string token;
    private readonly HttpClient http;
    private long nextId;

    public async Task<ZecneroWalletResponse> CallAsync(string method, object parameters, CancellationToken ct)
    {
        var body = JsonConvert.SerializeObject(new
        {
            jsonrpc = "2.0",
            id = Interlocked.Increment(ref nextId),
            method,
            @params = parameters ?? new object(),
        });

        string text;
        HttpStatusCode status;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.ConnectionClose = true;
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");

            using var response = await http.SendAsync(request, ct);

            status = response.StatusCode;
            text = await response.Content.ReadAsStringAsync(ct);
        }

        catch(OperationCanceledException) when(ct.IsCancellationRequested)
        {
            throw;
        }

        catch(Exception ex)
        {
            throw new ZecneroWalletUnknownOutcomeException($"The wallet service did not answer '{method}'", ex);
        }

        // The token is checked before anything is dispatched.
        if(status == HttpStatusCode.Unauthorized)
            return new ZecneroWalletResponse { ErrorKind = "Unauthorized", ErrorMessage = "The wallet service refused the token" };

        JObject reply;

        try
        {
            reply = JObject.Parse(text);
        }

        catch(Exception ex)
        {
            throw new ZecneroWalletUnknownOutcomeException($"The wallet service answered '{method}' with HTTP {(int) status} and no JSON-RPC reply", ex);
        }

        if(reply["error"] is JObject error)
        {
            return new ZecneroWalletResponse
            {
                ErrorKind = error["data"]?["kind"]?.Value<string>() ?? $"JsonRpc{error.Value<int?>("code")}",
                ErrorMessage = error.Value<string>("message"),
            };
        }

        if(status != HttpStatusCode.OK || reply["result"] == null)
            throw new ZecneroWalletUnknownOutcomeException($"The wallet service answered '{method}' with HTTP {(int) status} and no result");

        return new ZecneroWalletResponse { Result = reply["result"] };
    }
}

public static class ZecneroWalletCommands
{
    public const string GetInfo = "getinfo";
    public const string Balance = "balance";
    public const string Send = "send";
    public const string Shield = "shield";
    public const string TxStatus = "tx_status";
    public const string ValidateAddress = "validate_address";
}

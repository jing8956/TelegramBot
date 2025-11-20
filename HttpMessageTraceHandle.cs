using System.Text;
using Microsoft.Extensions.ObjectPool;

namespace TelegramBot;

public class HttpMessageTraceHandle : DelegatingHandler
{
    private readonly ObjectPool<StringBuilder> _pool;
    private readonly ILogger<HttpMessageTraceHandle> _logger;

    public HttpMessageTraceHandle(
        ObjectPool<StringBuilder> pool,
        ILogger<HttpMessageTraceHandle> logger)
    {
        _pool = pool;
        _logger = logger;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!_logger.IsEnabled(LogLevel.Trace)) return await base.SendAsync(request, cancellationToken);

        var sb = _pool.Get();
        sb.AppendFormat("Request URL: {0}", request.RequestUri); sb.AppendLine();
        sb.AppendLine("---");
        sb.AppendFormat("{0} {1} HTTP/{2}", request.Method, request.RequestUri?.PathAndQuery, request.Version); sb.AppendLine();

        static void AppendHeader(StringBuilder sb, KeyValuePair<string, IEnumerable<string>> header)
        {
            sb.Append(header.Key);
            sb.Append(": ");
            using var en = header.Value.GetEnumerator();
            if (en.MoveNext())
            {
                sb.Append(en.Current);
                while (en.MoveNext())
                {
                    sb.Append(", ");
                    sb.Append(en.Current);
                }
            }

            sb.AppendLine();
        }

        foreach (var header in request.Headers) AppendHeader(sb, header);
        if (request.Content != null)
        {
            foreach (var header in request.Content.Headers) AppendHeader(sb, header);
            sb.AppendLine();
            sb.AppendLine(await request.Content.ReadAsStringAsync(cancellationToken));
        }
        sb.AppendLine("---");

        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            sb.AppendFormat("HTTP/{0} {1:D} {2}", response.Version, response.StatusCode, response.ReasonPhrase);
            sb.AppendLine();
            foreach (var header in response.Headers) AppendHeader(sb, header);
            if (response.Content != null)
            {
                foreach (var header in response.Content.Headers) AppendHeader(sb, header);
                sb.AppendLine();
                sb.Append(await response.Content.ReadAsStringAsync(cancellationToken));
            }

            return response;
        }
        catch (Exception e)
        {
            sb.Append(e.ToString());
            throw;
        }
        finally
        {
            _logger.LogTrace("Http Trace Log. {HttpContent}", sb);
            _pool.Return(sb);
        }
    }
}

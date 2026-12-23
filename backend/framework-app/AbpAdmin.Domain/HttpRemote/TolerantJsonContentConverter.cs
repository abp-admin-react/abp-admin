using System;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HttpAgent;

namespace AbpAdmin.HttpRemote;

// 外部约束：网关可能返回 HTML 错误页，HttpAgent 默认反序列化会抛异常。修改风险：移除兼容处理会让调用方拿不到 HTTP 状态码。
public class TolerantJsonContentConverter<TResult> : HttpContentConverterBase<TResult>
{
    public override TResult? Read(HttpContentConverterContext context, CancellationToken cancellationToken)
    {
        try
        {
            return JsonSerializer.Deserialize<TResult>(context.ResponseMessage.Content.ReadAsStream(cancellationToken));
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return default;
        }
    }

    public override async Task<TResult?> ReadAsync(
        HttpContentConverterContext context, CancellationToken cancellationToken)
    {
        try
        {
            return await context.ResponseMessage.Content.ReadFromJsonAsync<TResult>(cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return default;
        }
    }
}

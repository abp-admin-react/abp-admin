using System.Collections.Generic;

namespace AbpAdmin.ClientErrors;

/// <summary>任务或批量操作在 HTTP 200 响应中携带的失败信息，不包含原始异常。</summary>
public class ClientFailureDto
{
    /// <summary>公开错误码，未匹配具体错误时使用通用操作失败码。</summary>
    public string Code { get; set; } = ClientErrorCodes.OperationFailed;

    /// <summary>
    /// 安全文案（必填）。来自静态客户资源或通用兜底。
    /// 投影核心保证非空；绝不包含内部异常原文、SQL、路径等敏感信息。
    /// </summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>原请求的关联号，历史记录可能为空。</summary>
    public string? CorrelationId { get; set; }

    /// <summary>
    /// 公开字段结果（仅包含批准字段）。
    /// 空字典表示无批准字段；调用方无需判空。
    /// 键使用客户端 lowerCamelCase，与管理端兼容字段并存时区分大小写。
    /// </summary>
    public Dictionary<string, object?> Data { get; set; } = new();
}

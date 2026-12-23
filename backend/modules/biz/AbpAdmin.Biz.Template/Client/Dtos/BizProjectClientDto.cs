using System;

namespace AbpAdmin.Biz.Template.Client.Dtos;

/// <summary>客户响应不包含审计字段，复用管理端 DTO 会暴露内部用户标识。</summary>
public class BizProjectClientDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = default!;

    public string? Description { get; set; }
}

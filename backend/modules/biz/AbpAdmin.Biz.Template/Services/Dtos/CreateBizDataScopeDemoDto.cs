using System;
using System.ComponentModel.DataAnnotations;

namespace AbpAdmin.Biz.Template.Services.Dtos;

public class CreateBizDataScopeDemoDto
{
    [Required]
    [StringLength(128)]
    public string Name { get; set; } = default!;

    public Guid? OrganizationUnitId { get; set; }
}

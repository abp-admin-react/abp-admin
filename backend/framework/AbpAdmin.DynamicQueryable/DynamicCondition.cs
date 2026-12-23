using System.ComponentModel.DataAnnotations;

namespace AbpAdmin.Linq.DynamicQueryable;

public class DynamicCondition
{
    [Required]
    public string Field { get; set; } = default!;

    public DynamicLogic Logic { get; set; } = DynamicLogic.And;

    public DynamicComparison Comparison { get; set; } = DynamicComparison.Equal;

    public string? Value { get; set; }
}


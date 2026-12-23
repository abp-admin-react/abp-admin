namespace AbpAdmin.Linq.DynamicQueryable;

public enum DynamicLogic
{
    And = 0,
    Or = 1,
}

public enum DynamicComparison
{
    Equal = 0,
    NotEqual = 1,
    LessThan = 2,
    LessThanOrEqual = 3,
    GreaterThan = 4,
    GreaterThanOrEqual = 5,
    StartsWith = 6,
    NotStartsWith = 7,
    EndsWith = 8,
    NotEndsWith = 9,
    Contains = 10,
    NotContains = 11,
    Null = 12,
    NotNull = 13,
}

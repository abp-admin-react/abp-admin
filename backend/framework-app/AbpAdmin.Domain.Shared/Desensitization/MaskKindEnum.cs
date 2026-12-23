using System.ComponentModel;

namespace AbpAdmin.Desensitization;

public enum MaskKindEnum
{
    [Description("自定义")]
    Custom = 0,

    [Description("手机号")]
    Mobile = 1,

    [Description("邮箱")]
    Email = 2,

    [Description("身份证号")]
    IdCard = 3,

    [Description("银行卡号")]
    BankCard = 4,

    [Description("座机")]
    FixedPhone = 5,

    [Description("中文姓名")]
    ChineseName = 6,

    [Description("口令")]
    Password = 7,
}

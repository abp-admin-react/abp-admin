using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EasyAbp.Abp.Aliyun.Common;
using EasyAbp.Abp.Aliyun.Common.Model;
using EasyAbp.Abp.TencentCloud.Common;
using EasyAbp.Abp.TencentCloud.Common.Requester;
using EasyAbp.Abp.TencentCloud.Sms.SendSms;
using AliyunRequest = EasyAbp.Abp.Aliyun.Common.Model.ICommonRequest;
using AliyunResponse = EasyAbp.Abp.Aliyun.Common.Model.ICommonResponse;
using TencentRequest = EasyAbp.Abp.TencentCloud.Common.Models.ICommonRequest;
using TencentResponse = EasyAbp.Abp.TencentCloud.Common.Models.ICommonResponse;

namespace AbpAdmin.Notifications;

public class RecordingAliyunApiRequester : IAliyunApiRequester
{
    public List<(AliyunRequest Request, string Url)> Calls { get; } = new();

    public string NextResponseCode { get; set; } = "OK";

    public Task<TResponse> SendRequestAsync<TResponse>(AliyunRequest request, string url)
        where TResponse : AliyunResponse
    {
        Calls.Add((request, url));

        var response = Activator.CreateInstance<TResponse>();
        if (response is CommonResponse commonResponse)
        {
            commonResponse.Code = NextResponseCode;
            commonResponse.Message = NextResponseCode == "OK" ? "OK" : "mock failure";
        }

        return Task.FromResult(response);
    }

    public void Reset()
    {
        Calls.Clear();
        NextResponseCode = "OK";
    }
}

public class RecordingTencentCloudApiRequester : ITencentCloudApiRequester
{
    public List<(TencentRequest Request, string? EndPoint, AbpTencentCloudCommonOptions? Options)> Calls { get; } = new();

    public string NextStatusCode { get; set; } = "Ok";

    public Task<TResponse> SendRequestAsync<TResponse>(TencentRequest request, string endpoint)
        where TResponse : TencentResponse
    {
        return SendRequestAsync<TResponse>(request, endpoint, null!);
    }

    public Task<TResponse> SendRequestAsync<TResponse>(TencentRequest request, string endpoint, AbpTencentCloudCommonOptions options)
        where TResponse : TencentResponse
    {
        Calls.Add((request, endpoint, options));

        var response = Activator.CreateInstance<TResponse>();
        if (response is SendSmsResponse sendSmsResponse)
        {
            sendSmsResponse.SendStatusSet = new List<SendStatusSet>
            {
                new() { Code = NextStatusCode, Message = NextStatusCode }
            };
        }

        return Task.FromResult(response);
    }

    public void Reset()
    {
        Calls.Clear();
        NextStatusCode = "Ok";
    }
}

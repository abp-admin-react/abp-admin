using System;
using System.Collections.Generic;
using AbpAdmin.ClientErrors;

namespace AbpAdmin.Domain.ClientErrors;

public static class BusinessDataFilter
{
    private static readonly ApprovedDataFieldSet DefaultApprovedFields = new(
        new[] { ClientErrorFieldNames.CorrelationId });

    public static IReadOnlyDictionary<string, object?> FilterDefault(
        IReadOnlyDictionary<string, object?>? source)
    {
        return DefaultApprovedFields.Filter(source);
    }

    public static IReadOnlyDictionary<string, object?> FilterWithApprovedFields(
        IReadOnlyDictionary<string, object?>? source,
        ApprovedDataFieldSet approvedFields)
    {
        if (approvedFields == null)
        {
            throw new ArgumentNullException(nameof(approvedFields));
        }

        return approvedFields.Filter(source);
    }

    public static IReadOnlyDictionary<string, object?> FilterWithEndpointRegistration(
        IReadOnlyDictionary<string, object?>? source,
        AdminErrorEndpointRegistration? registration)
    {
        if (registration == null || registration.ApprovedDataFields == null
            || registration.ApprovedDataFields.Count == 0)
        {
            return new Dictionary<string, object?>();
        }

        var approvedFields = new ApprovedDataFieldSet(registration.ApprovedDataFields);
        return approvedFields.Filter(source);
    }
}
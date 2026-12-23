import { request } from "@umijs/max";

export async function getApiDataDictionaryDataDictionary(
  params: API.getApiDataDictionaryDataDictionaryParams,
  options?: { [key: string]: any }
) {
  return request<API.PagedResultDto1DataDictionaryDto>(
    "/api/data-dictionary/data-dictionary",
    {
      method: "GET",
      params: {
        ...params,
      },
      ...(options || {}),
    }
  );
}

export async function postApiDataDictionaryDataDictionary(
  body: API.DataDictionaryCreateDto,
  options?: { [key: string]: any }
) {
  return request<API.DataDictionaryDto>(
    "/api/data-dictionary/data-dictionary",
    {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
      },
      data: body,
      ...(options || {}),
    }
  );
}

export async function getApiDataDictionaryDataDictionaryId(
  params: API.getApiDataDictionaryDataDictionaryIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.DataDictionaryDto>(
    `/api/data-dictionary/data-dictionary/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

export async function putApiDataDictionaryDataDictionaryId(
  params: API.putApiDataDictionaryDataDictionaryIdParams,
  body: API.DataDictionaryUpdateDto,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<API.DataDictionaryDto>(
    `/api/data-dictionary/data-dictionary/${param0}`,
    {
      method: "PUT",
      headers: {
        "Content-Type": "application/json",
      },
      params: { ...queryParams },
      data: body,
      ...(options || {}),
    }
  );
}

export async function deleteApiDataDictionaryDataDictionaryId(
  params: API.deleteApiDataDictionaryDataDictionaryIdParams,
  options?: { [key: string]: any }
) {
  const { id: param0, ...queryParams } = params;
  return request<any>(`/api/data-dictionary/data-dictionary/${param0}`, {
    method: "DELETE",
    params: { ...queryParams },
    ...(options || {}),
  });
}

export async function getApiDataDictionaryDataDictionaryByCodeCode(
  params: API.getApiDataDictionaryDataDictionaryByCodeCodeParams,
  options?: { [key: string]: any }
) {
  const { code: param0, ...queryParams } = params;
  return request<API.DataDictionaryDto>(
    `/api/data-dictionary/data-dictionary/by-code/${param0}`,
    {
      method: "GET",
      params: { ...queryParams },
      ...(options || {}),
    }
  );
}

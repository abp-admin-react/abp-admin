import { request } from '@umijs/max';

export type FeatureDto = {
  name: string;
  displayName?: string;
  value?: string;
  description?: string;
  parentName?: string;
  valueType?: { name?: string };
};

export type FeatureGroup = {
  name: string;
  displayName?: string;
  features?: FeatureDto[];
};

function providerKeyParams(providerName: string, providerKey?: string) {
  return providerKey === undefined
    ? { providerName }
    : { providerName, providerKey };
}

export async function getFeatures(providerName: string, providerKey?: string) {
  return request<{ groups: FeatureGroup[] }>(
    '/api/feature-management/features',
    {
      method: 'GET',
      params: providerKeyParams(providerName, providerKey),
    },
  );
}

export async function updateFeatures(
  providerName: string,
  providerKey: string | undefined,
  features: { name: string; value: string }[],
) {
  return request('/api/feature-management/features', {
    method: 'PUT',
    params: providerKeyParams(providerName, providerKey),
    data: { features },
  });
}

export async function deleteFeatures(
  providerName: string,
  providerKey?: string,
) {
  return request('/api/feature-management/features', {
    method: 'DELETE',
    params: providerKeyParams(providerName, providerKey),
  });
}

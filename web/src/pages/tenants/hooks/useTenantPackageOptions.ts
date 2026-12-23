import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { getTenantPackages } from '@/abp/tenantPackages';

const PACKAGE_SELECT_MAX = 100;
export const tenantPackageOptionsKey = [
  'tenant-package-options',
  PACKAGE_SELECT_MAX,
] as const;

export function useTenantPackageOptions(enabled = true) {
  const [keyword, setKeyword] = useState('');
  const query = useQuery({
    queryKey: [...tenantPackageOptionsKey, keyword],
    enabled,
    queryFn: ({ signal }) =>
      getTenantPackages(
        {
          current: 1,
          pageSize: PACKAGE_SELECT_MAX,
          filter: keyword || undefined,
        },
        signal,
      ),
    staleTime: 60_000,
    retry: false,
  });
  const remote =
    !!keyword || (query.data?.totalCount ?? 0) > PACKAGE_SELECT_MAX;
  return {
    options: (query.data?.items ?? []).map((x) => ({
      value: x.id,
      disabled: x.menuCount === 0,
      label: `${x.name}（${x.menuCount} 个菜单）`,
    })),
    loading: query.isFetching,
    failed: query.isError,
    searching: !!keyword,
    refetch: query.refetch,
    search: remote
      ? {
          filterOption: false as const,
          onSearch: (value: string) => setKeyword(value.trim()),
        }
      : { optionFilterProp: 'label' },
    onOpenChange: (visible: boolean) => {
      if (!visible) setKeyword('');
    },
  };
}

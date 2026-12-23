import { queryOptions, useQuery } from '@tanstack/react-query';
import {
  type DataDictionaryItemView,
  getDataDictionaryByCode,
} from '@/abp/dataDictionary';

export const dictionaryQueryKey = (code: string) =>
  ['data-dictionary', code] as const;

export function dictionaryQuery(code: string) {
  return queryOptions({
    queryKey: dictionaryQueryKey(code),
    queryFn: () => getDataDictionaryByCode(code),
    staleTime: 10 * 60 * 1000,
    gcTime: 10 * 60 * 1000,
    retry: 1,
  });
}

export function useDictionary(code: string) {
  const query = useQuery({
    ...dictionaryQuery(code),
    enabled: !!code,
    refetchOnWindowFocus: false,
  });

  return {
    items: query.data?.items ?? [],
    loading: query.isLoading,
    isError: query.isError,
    valueEnum: toValueEnum(query.data?.items),
    options: toOptions(query.data?.items),
  };
}

function toValueEnum(items?: DataDictionaryItemView[]) {
  return Object.fromEntries(
    (items ?? []).map((it) => [
      it.code,
      { text: it.displayText, color: it.tagType ?? undefined },
    ]),
  );
}

function toOptions(items?: DataDictionaryItemView[]) {
  return (items ?? []).map((it) => ({
    label: it.displayText ?? it.code ?? '',
    value: it.code ?? '',
  }));
}

import { type GridQuery, postGridQuery } from './gridQuery';
import { request } from '@umijs/max';
import { isNotFound } from '@/requestErrorConfig';

const path = '/api/app/data-dictionary-view';

export type DataDictionaryListItem = {
  id: string;
  code: string;
  displayText: string;
  description: string | null;
  isStatic: boolean;
};

export type DataDictionaryView = Pick<DataDictionaryListItem, 'code' | 'displayText' | 'description' | 'isStatic'> & {
  items: DataDictionaryItemView[];
};

export type DataDictionaryItemView = {
  code: string;
  displayText: string;
  description: string | null;
  isStatic: boolean;
  tagType: string | null;
  order: number;
};

export type DataDictionaryItemSaveInput = {
  code: string;
  displayText: string;
  description?: string | null;
  tagType?: string | null;
};

export async function getDataDictionaryByCode(code: string): Promise<DataDictionaryView | null> {
  try {
    return (await request<DataDictionaryView | null>(`${path}/${encodeURIComponent(code)}`)) ?? null;
  } catch (error) {
    if (isNotFound(error)) return null;
    throw error;
  }
}

export async function createDataDictionary(input: {
  code: string;
  displayText: string;
  description?: string | null;
}) {
  return request<DataDictionaryView>(path, {
    method: 'POST',
    data: input,
  });
}

export async function deleteDataDictionary(code: string) {
  return request<void>(`${path}/${encodeURIComponent(code)}`, {
    method: 'DELETE',
  });
}

export async function saveDataDictionaryItems(
  dictionaryCode: string,
  input: {
    displayText: string;
    description?: string | null;
    items: DataDictionaryItemSaveInput[];
  },
) {
  return request<DataDictionaryView>(`${path}/${encodeURIComponent(dictionaryCode)}/items`, {
    method: 'PUT',
    data: input,
  });
}

export function queryDataDictionaries(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<DataDictionaryListItem>(
    '/api/app/data-dictionary-view/query',
    input,
    signal,
  );
}

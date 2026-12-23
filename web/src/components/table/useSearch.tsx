import { Button, Flex, Input } from 'antd';
import { useState } from 'react';
import FiltersButton from './Filters';
import { type Filters, filterFields, type SearchOptions } from './fields';
import type { FilterColumn } from './validation';

type Conditions = { keyword: string; filters: Filters };

function SearchControls({
  name,
  search,
  fields,
  value,
  onChange,
}: Pick<SearchOptions, 'name' | 'search'> & {
  fields: FilterColumn[];
  value: Conditions;
  onChange: (conditions: Conditions) => void;
}) {
  const [draft, setDraft] = useState(value.keyword);
  return (
    <Flex align="center" gap={8} wrap style={{ maxWidth: '100%' }}>
      <Input.Search
        aria-label={search?.label ?? `搜索${name}`}
        placeholder={search?.placeholder ?? '输入关键词搜索'}
        style={{ width: 'min(280px, 55vw)', minWidth: 0 }}
        allowClear
        maxLength={512}
        enterKeyHint="search"
        autoCapitalize="none"
        autoCorrect="off"
        spellCheck={false}
        enterButton={search?.enterButton}
        value={draft}
        onChange={(event) => setDraft(event.target.value)}
        onSearch={(text, event) => {
          const key = event?.nativeEvent;
          if (
            key instanceof KeyboardEvent &&
            (key.isComposing || key.keyCode === 229)
          )
            return;
          const keyword = text.trim();
          setDraft(keyword);
          if (keyword !== value.keyword) onChange({ ...value, keyword });
        }}
      />
      {fields.length > 0 && (
        <FiltersButton
          name={name}
          fields={fields}
          value={value.filters}
          onChange={(filters) => onChange({ ...value, filters })}
        />
      )}
      {(value.keyword || value.filters.length > 0) && (
        <Button
          onClick={() => {
            setDraft('');
            onChange({ keyword: '', filters: [] });
          }}
        >
          清空筛选
        </Button>
      )}
    </Flex>
  );
}

export function useSearch<T>(
  options: SearchOptions<T>,
  recordId?: React.Key,
  initial?: Conditions,
) {
  const defaults = {
    recordId,
    keyword: initial?.keyword ?? '',
    filters: initial?.filters ?? options.initialFilters ?? [],
  };
  const [value, setValue] = useState(defaults);
  if (recordId !== value.recordId) setValue(defaults);
  const fields = filterFields(options);
  return {
    ...value,
    fields,
    searchBox: (
      <SearchControls
        key={recordId}
        name={options.name}
        search={options.search}
        fields={fields}
        value={value}
        onChange={(next) => setValue({ ...next, recordId })}
      />
    ),
  };
}

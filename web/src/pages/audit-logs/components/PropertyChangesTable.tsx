import { Input, Table, type TableColumnsType } from 'antd';
import { useMemo, useState } from 'react';
import { matchesKeyword } from '@/components/table/localValues';

export interface PropertyChangeRow {
  propertyName?: string;
  originalValue?: string;
  newValue?: string;
}

const columns: TableColumnsType<PropertyChangeRow> = [
  { title: '属性', dataIndex: 'propertyName', width: '26%' },
  { title: '原值', dataIndex: 'originalValue' },
  { title: '新值', dataIndex: 'newValue' },
];

export default function PropertyChangesTable({
  propertyChanges = [],
}: {
  propertyChanges?: PropertyChangeRow[];
}) {
  const [keyword, setKeyword] = useState('');
  const term = propertyChanges.length > 10 ? keyword.trim() : '';
  const rows = useMemo(
    () => propertyChanges.map((row, key) => ({ ...row, key })),
    [propertyChanges],
  );
  return (
    <>
      {propertyChanges.length > 10 && (
        <Input.Search
          aria-label="搜索属性变更"
          placeholder="搜索属性、原值或新值"
          allowClear
          style={{ marginBottom: 8, maxWidth: 320 }}
          value={keyword}
          onChange={(event) => setKeyword(event.target.value)}
        />
      )}
      <Table
        aria-label="属性变更"
        size="small"
        pagination={{ defaultPageSize: 20, hideOnSinglePage: true }}
        columns={columns}
        tableLayout="fixed"
        dataSource={
          term
            ? rows.filter((row) =>
                matchesKeyword(
                  row,
                  ['propertyName', 'originalValue', 'newValue'],
                  term,
                ),
              )
            : rows
        }
        scroll={{ x: 460 }}
      />
    </>
  );
}

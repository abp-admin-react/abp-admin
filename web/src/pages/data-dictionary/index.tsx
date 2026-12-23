import { PageContainer, ProCard } from '@ant-design/pro-components';
import { Empty, Flex } from 'antd';
import { useState } from 'react';
import type { DataDictionaryListItem } from '@/abp/dataDictionary';
import DictionaryItemEditor from './components/DictionaryItemEditor';
import DictionaryList from './components/DictionaryList';

export default function DataDictionaryPage() {
  const [selected, setSelected] = useState<
    DataDictionaryListItem | undefined
  >();

  return (
    <PageContainer>
      <Flex align="start" gap={12} wrap>
        <ProCard style={{ flex: '1 1 380px', minWidth: 0 }} ghost>
          <DictionaryList selectedId={selected?.id} onSelect={setSelected} />
        </ProCard>
        <ProCard style={{ flex: '2 1 420px', minWidth: 0 }} ghost>
          {selected ? (
            <DictionaryItemEditor key={selected.id} dictionary={selected} />
          ) : (
            <Empty description="请先选择一个字典" />
          )}
        </ProCard>
      </Flex>
    </PageContainer>
  );
}

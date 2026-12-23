import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useAccess, useModel } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  Form,
  Input,
  Modal,
  Popconfirm,
  Select,
  Space,
  Table,
  type TableColumnsType,
  Tag,
} from 'antd';
import type React from 'react';
import { useEffect, useMemo, useState } from 'react';
import {
  type DataDictionaryListItem,
  getDataDictionaryByCode,
  saveDataDictionaryItems,
} from '@/abp/dataDictionary';
import { localSorter } from '@/components/table/localValues';
import { useLocalRows } from '@/components/table/useLocalRows';
import { dictionaryQuery } from '@/hooks/useDictionary';

interface EditableItem {
  _key: string;
  code: string;
  displayText?: string;
  description?: string;
  tagType?: string;
  isStatic?: boolean;
}

let newItemKeySeq = 0;

interface DictionaryItemEditorProps {
  dictionary: DataDictionaryListItem;
}

const DictionaryItemEditor: React.FC<DictionaryItemEditorProps> = ({
  dictionary,
}) => {
  const { message } = App.useApp();
  const { canUpdateDataDictionary } = useAccess();
  const { initialState } = useModel('@@initialState');
  const tagTypeOptions = (initialState?.dataDictionaryTagTypes ?? []).map(
    (v) => ({
      label: v,
      value: v,
    }),
  );
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState<EditableItem[]>();
  const [editing, setEditing] = useState<EditableItem>();
  const [form] = Form.useForm<EditableItem>();
  const [saving, setSaving] = useState(false);
  useEffect(() => {
    if (!canUpdateDataDictionary) setEditing(undefined);
  }, [canUpdateDataDictionary]);

  const query = dictionaryQuery(dictionary.code);
  const viewQuery = useQuery({
    ...query,
    enabled: !!dictionary.code,
    staleTime: 0,
    refetchOnWindowFocus: false,
  });

  const items = useMemo<EditableItem[]>(
    () =>
      draft ??
      (viewQuery.data?.items ?? []).map((it) => ({
        _key: `stored:${it.code ?? ''}`,
        code: it.code ?? '',
        displayText: it.displayText,
        description: it.description ?? undefined,
        tagType: it.tagType ?? undefined,
        isStatic: it.isStatic,
      })),
    [draft, viewQuery.data?.items],
  );

  const isStaticDict = !!dictionary.isStatic;
  const canSave =
    canUpdateDataDictionary &&
    viewQuery.isSuccess &&
    !!viewQuery.data &&
    !viewQuery.isFetching &&
    !editing;

  const save = async () => {
    if (!canSave || saving) return;
    if (items.some((it) => !it.code || !it.displayText)) {
      message.error('编码与显示名不能为空');
      return;
    }
    if (new Set(items.map((it) => it.code)).size !== items.length) {
      message.error('编码不能重复');
      return;
    }

    setSaving(true);
    try {
      const view = await getDataDictionaryByCode(dictionary.code);
      if (!view) {
        throw new Error('字典已被删除，请刷新列表');
      }
      const saved = await saveDataDictionaryItems(dictionary.code, {
        displayText: view.displayText ?? dictionary.displayText ?? '',
        description: view.description ?? null,
        items: items.map((it) => ({
          code: it.code,
          displayText: it.displayText ?? '',
          description: it.description,
          tagType: it.tagType,
        })),
      });

      await queryClient.cancelQueries({ queryKey: query.queryKey });
      queryClient.setQueryData(query.queryKey, saved);
      setDraft(undefined);
      message.success('已保存');
    } catch (e) {
      message.error(
        e instanceof Error && e.message
          ? e.message
          : '保存失败，请检查输入后重试',
      );
    } finally {
      setSaving(false);
    }
  };

  const openEditor = (row: EditableItem) => {
    form.setFieldsValue({
      ...row,
      description: row.description,
      tagType: row.tagType,
    });
    setEditing(row);
  };
  const columns: TableColumnsType<EditableItem> = [
    {
      dataIndex: 'code',
      sorter: localSorter('code'),
      title: '编码',
      ellipsis: true,
    },
    {
      dataIndex: 'displayText',
      sorter: localSorter('displayText'),
      title: '显示名',
      ellipsis: true,
    },
    {
      dataIndex: 'description',
      sorter: localSorter('description'),
      title: '描述',
      ellipsis: true,
    },
    {
      dataIndex: 'tagType',
      sorter: localSorter('tagType'),
      title: '标签颜色',
      render: (value) => (value ? <Tag color={value}>{value}</Tag> : '—'),
    },
    {
      dataIndex: 'isStatic',
      sorter: localSorter('isStatic'),
      title: '静态',
      render: (value) => (
        <Tag color={value ? 'blue' : undefined}>
          {value ? '静态' : '可编辑'}
        </Tag>
      ),
    },
  ];
  if (canUpdateDataDictionary && viewQuery.data) {
    columns.push({
      key: 'actions',
      fixed: 'right',

      title: '操作',
      render: (_, data) => (
        <Space>
          <Button
            type="link"
            size="small"
            disabled={saving}
            onClick={() => openEditor(data)}
          >
            编辑
          </Button>
          {!isStaticDict && !data.isStatic && (
            <Popconfirm
              title="移除此字典项？保存全部后生效。"
              onConfirm={() =>
                setDraft(items.filter((r) => r._key !== data._key))
              }
            >
              <Button type="link" size="small" disabled={saving}>
                删除
              </Button>
            </Popconfirm>
          )}
        </Space>
      ),
    });
  }
  const { dataSource, searchBox } = useLocalRows(items, {
    columns,
    name: '字典项',
    keywordFields: ['code', 'displayText', 'description', 'tagType'],
    kinds: { isStatic: 'boolean' },
    choices: { isStatic: { true: '静态', false: '可编辑' } },
  });
  return (
    <>
      {(viewQuery.isError || (viewQuery.isSuccess && !viewQuery.data)) && (
        <Alert
          type="error"
          showIcon
          title={viewQuery.isError ? '字典项加载失败' : '字典已不存在'}
          action={
            <Button onClick={() => void viewQuery.refetch()}>重试</Button>
          }
        />
      )}
      {canUpdateDataDictionary && !isStaticDict && (
        <Alert
          type="info"
          showIcon
          style={{ marginBottom: 12 }}
          title="保存是对全部字典项的一次性全量提交：列表里没有的项会被删除。本页面不支持并发编辑，后保存的会覆盖先保存的。"
        />
      )}
      {canUpdateDataDictionary && isStaticDict && (
        <Alert
          type="warning"
          showIcon
          style={{ marginBottom: 12 }}
          title="这是静态字典（由代码定义并随种子写入）：只允许改显示名，不允许改编码、不允许删除、不允许新增。种子只在首次写入/补缺失项，您的修改不会被重新部署重置。"
        />
      )}
      <Space wrap style={{ marginBottom: 8 }}>
        {searchBox}
        {canUpdateDataDictionary && viewQuery.data && !isStaticDict && (
          <Button
            disabled={saving}
            onClick={() =>
              openEditor({
                _key: `draft:${++newItemKeySeq}`,
                code: '',
                displayText: '',
                isStatic: false,
              })
            }
          >
            新增字典项
          </Button>
        )}
      </Space>
      <Table<EditableItem>
        aria-label="字典项"
        size="middle"
        rowKey="_key"
        scroll={{ x: 'max-content' }}
        columns={columns}
        loading={viewQuery.isLoading}
        dataSource={dataSource}
        pagination={{ defaultPageSize: 20, hideOnSinglePage: true }}
      />
      <Modal
        open={!!editing && canUpdateDataDictionary}
        forceRender
        title="编辑字典项"
        onCancel={() => setEditing(undefined)}
        onOk={() => form.submit()}
      >
        <Form
          form={form}
          layout="vertical"
          onFinish={(values) => {
            if (!editing || !canUpdateDataDictionary) return;
            const item = { ...editing, ...values };
            setDraft(
              items.some((r) => r._key === item._key)
                ? items.map((r) => (r._key === item._key ? item : r))
                : [...items, item],
            );
            setEditing(undefined);
          }}
        >
          <Form.Item
            name="code"
            label="编码"
            rules={[{ required: true, whitespace: true }]}
          >
            <Input disabled={isStaticDict || editing?.isStatic} />
          </Form.Item>
          <Form.Item
            name="displayText"
            label="显示名"
            rules={[{ required: true, whitespace: true }]}
          >
            <Input />
          </Form.Item>
          <Form.Item name="description" label="描述">
            <Input />
          </Form.Item>
          <Form.Item name="tagType" label="标签颜色">
            <Select options={tagTypeOptions} allowClear />
          </Form.Item>
        </Form>
      </Modal>
      {canUpdateDataDictionary && (
        <Button
          type="primary"
          onClick={save}
          loading={saving}
          disabled={!canSave}
          style={{ marginTop: 16 }}
        >
          保存全部字典项
        </Button>
      )}
    </>
  );
};

export default DictionaryItemEditor;

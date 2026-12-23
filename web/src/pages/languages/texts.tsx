import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess, useSearchParams } from '@umijs/max';
import {
  App,
  Button,
  Empty,
  Input,
  Modal,
  Select,
  Space,
  Switch,
  Typography,
} from 'antd';
import { useEffect, useState } from 'react';
import {
  type EnabledLanguage,
  getEnabledLanguages,
  getLanguageTextResourceNames,
  type LanguageText,
  queryLanguageTexts,
  restoreLanguageText,
  updateLanguageText,
} from '@/abp/localizationAdmin';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

const textKey = (text: LanguageText) =>
  JSON.stringify([text.resourceName, text.cultureName, text.name]);

function LanguageTextsPage({ culture }: { culture: string }) {
  const { message, modal } = App.useApp();
  const [resourceNames, setResourceNames] = useState<string[]>([]);
  const [languages, setLanguages] = useState<EnabledLanguage[]>();
  const [base, setBaseCulture] = useState<string>();
  const [target, setTargetCulture] = useState<string>();
  const linked = languages?.find((item) => item.cultureName === culture);
  const baseCulture =
    base ??
    languages?.find((item) => item.cultureName !== linked?.cultureName)
      ?.cultureName ??
    languages?.[0]?.cultureName ??
    '';
  const targetCulture =
    target ??
    (culture
      ? linked?.cultureName
      : (languages?.[1]?.cultureName ?? languages?.[0]?.cultureName)) ??
    '';
  const [editing, setEditing] = useState<LanguageText>();
  const [editingValue, setEditingValue] = useState<string>('');
  const [onlyEmpty, setOnlyEmpty] = useState(false);
  const [saving, setSaving] = useState(false);
  const scope = JSON.stringify([targetCulture, baseCulture, onlyEmpty]);
  const access = useAccess();
  useEffect(() => {
    setEditing(undefined);
    setEditingValue('');
  }, [access.canEditLanguageTexts, scope]);

  useEffect(() => {
    getLanguageTextResourceNames()
      .then((res) => {
        setResourceNames(res.items || []);
      })
      .catch(() => message.error('加载资源列表失败，请刷新重试'));
    getEnabledLanguages()
      .then(setLanguages)
      .catch(() => {
        setLanguages([]);
        message.error('加载语言列表失败，请刷新重试');
      });
  }, [message]);

  const submitText = async (action: 'save' | 'restore') => {
    if (!editing || saving || !access.canEditLanguageTexts) return;
    const { resourceName, cultureName, name } = editing;
    if (
      !resourceName ||
      !cultureName ||
      !name ||
      cultureName !== targetCulture ||
      (action === 'restore' && !editing.isOverridden)
    )
      return;
    const key = { resourceName, cultureName, name };
    setSaving(true);
    try {
      if (action === 'restore') {
        await restoreLanguageText(key);
        message.success('已恢复默认');
      } else {
        await updateLanguageText({ ...key, value: editingValue });
        message.success('保存成功');
      }
      setEditing(undefined);
      grid.refresh();
    } catch (e: any) {
      message.error(
        e?.response?.data?.error?.message ||
          (action === 'restore' ? '恢复失败' : '保存失败'),
      );
    } finally {
      setSaving(false);
    }
  };

  const leave = (next: () => void) => {
    if (saving) return;
    if (!editing || editingValue === (editing.value ?? '')) return next();
    modal.confirm({
      title: '放弃未保存的译文？',
      content: `${editing.name} · ${targetCulture}`,
      okText: '放弃修改',
      cancelText: '继续编辑',
      okButtonProps: { danger: true },
      focusable: { autoFocusButton: 'cancel' },
      onOk: next,
    });
  };

  const renderCultureSelect = (
    label: string,
    value: string | undefined,
    onChange: (value: string) => void,
  ) => (
    <Space>
      <span>{label}</span>
      <Select
        aria-label={label}
        size="small"
        style={{ width: 140 }}
        value={value}
        disabled={saving}
        onChange={(value) => leave(() => onChange(value))}
        loading={!languages}
        options={languages?.map((lang) => ({
          value: lang.cultureName ?? '',
          label: lang.displayName ?? lang.cultureName,
        }))}
        allowClear={false}
      />
    </Space>
  );

  const columns: ProColumns<LanguageText>[] = [
    {
      sorter: true,
      title: '资源',
      dataIndex: 'resourceName',
      width: 110,
      ellipsis: true,
      search: resourceNames.length > 0,
      valueEnum: Object.fromEntries(resourceNames.map((name) => [name, name])),
    },
    {
      sorter: true,
      title: '文本键',
      dataIndex: 'name',
      width: 172,
      ellipsis: true,
    },
    {
      sorter: true,
      title: '原文',
      dataIndex: 'baseValue',
      ellipsis: true,
      render: (_, row) => row.baseValue || '（空）',
    },
    {
      sorter: true,
      title: '译文',
      dataIndex: 'value',
      ellipsis: true,
      render: (_, row) => row.value || '（空）',
    },
    {
      fixed: 'right',
      title: '操作',
      valueType: 'option',
      width: 72,
      render: (_, record) => (
        <Button
          disabled={saving}
          type="link"
          size="small"
          onClick={() => {
            setEditing(record);
            setEditingValue(record.value ?? '');
          }}
        >
          {access.canEditLanguageTexts ? '编辑' : '查看'}
        </Button>
      ),
    },
  ];
  const grid = useProQuery<LanguageText>(
    (input, signal) =>
      queryLanguageTexts(
        { cultureName: targetCulture, baseCultureName: baseCulture, onlyEmpty },
        input,
        signal,
      ),
    {
      name: '语言文本',
      remember: true,
      columns,
      recordId: scope,
    },
  );

  return (
    <PageContainer>
      <div className="admin-table-toolbar">
        {grid.searchBox}
        {renderCultureSelect('基准语言', baseCulture, setBaseCulture)}
        {renderCultureSelect('目标语言', targetCulture, setTargetCulture)}
        <Space>
          <Switch
            aria-label="只显示空值"
            checked={onlyEmpty}
            disabled={saving}
            onChange={(value) => leave(() => setOnlyEmpty(value))}
          />
          <span>只显示空值</span>
        </Space>
      </div>
      {targetCulture ? (
        <ProTable<LanguageText>
          key={scope}
          {...listDefaults}
          scroll={{ x: 630 }}
          aria-label="语言文本"
          rowKey={textKey}
          columns={columns}
          {...grid.queryProps}
        />
      ) : languages ? (
        <Empty
          description={
            culture && languages.length
              ? '目标语言未启用，请重新选择'
              : '没有可用的语言'
          }
        />
      ) : null}
      {editing && (
        <Modal
          open
          title={access.canEditLanguageTexts ? '编辑译文' : '查看译文'}
          onCancel={() => leave(() => setEditing(undefined))}
          cancelText={access.canEditLanguageTexts ? '取消' : '关闭'}
          cancelButtonProps={{ disabled: saving }}
          confirmLoading={saving}
          okText="保存"
          okButtonProps={{ hidden: !access.canEditLanguageTexts }}
          onOk={() => submitText('save')}
        >
          <Typography.Paragraph type="secondary">
            {editing.resourceName} / {editing.name}
          </Typography.Paragraph>
          <strong>原文（{baseCulture}）</strong>
          <Typography.Paragraph
            style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}
          >
            {editing.baseValue || '（空）'}
          </Typography.Paragraph>
          <label htmlFor="translation-content">译文（{targetCulture}）</label>
          <Input.TextArea
            id="translation-content"
            autoFocus
            rows={5}
            disabled={saving}
            readOnly={!access.canEditLanguageTexts}
            value={editingValue}
            onChange={(event) => setEditingValue(event.target.value)}
          />
          {access.canEditLanguageTexts && editing.isOverridden && (
            <Button
              type="link"
              disabled={saving}
              onClick={() =>
                modal.confirm({
                  title: `恢复「${editing.name}」的 ${targetCulture} 默认值？`,
                  content: '将删除当前层级对此语言的覆盖值，并放弃本次输入。',
                  okText: '恢复默认',
                  cancelText: '取消',
                  okButtonProps: { danger: true },
                  focusable: { autoFocusButton: 'cancel' },
                  onOk: () => submitText('restore'),
                })
              }
            >
              恢复默认
            </Button>
          )}
        </Modal>
      )}
    </PageContainer>
  );
}

export default function LanguageTexts() {
  const [params] = useSearchParams();
  const culture = params.get('culture') ?? '';
  return <LanguageTextsPage key={culture} culture={culture} />;
}

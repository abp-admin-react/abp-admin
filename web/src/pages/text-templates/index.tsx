import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess, useModel } from '@umijs/max';
import { Alert, App, Button, Input, Modal, Select, Typography } from 'antd';
import type React from 'react';
import { useEffect, useRef, useState } from 'react';
import {
  type EnabledLanguage,
  getEnabledLanguages,
  getLanguages,
} from '@/abp/localizationAdmin';
import {
  getTextTemplateContent,
  queryTextTemplates,
  restoreTextTemplate,
  type TextTemplate,
  updateTextTemplate,
} from '@/abp/textTemplates';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

const TextTemplatesPage: React.FC = () => {
  const { message, modal } = App.useApp();
  const { initialState } = useModel('@@initialState');
  const tenant = initialState?.currentTenant;
  const owner = tenant?.id ? `租户「${tenant.name || tenant.id}」` : '当前平台';
  const access = useAccess();
  const [languages, setLanguages] = useState<EnabledLanguage[]>([]);
  const [selectedCulture, setSelectedCulture] = useState<string | undefined>(
    undefined,
  );
  const [editingTemplate, setEditingTemplate] = useState<TextTemplate | null>(
    null,
  );
  const [editContent, setEditContent] = useState('');
  const [loading, setLoading] = useState(false);
  const contentRequest = useRef(0);
  const canEdit = (template: TextTemplate | null) =>
    access.canUpdateTextTemplates &&
    !!template &&
    (template.isSandboxed || access.canEditNonSandboxedTemplates);

  useEffect(() => {
    let current = true;
    setLanguages([]);
    const load = access.canManageLanguages
      ? getLanguages().then(({ items }) => items)
      : getEnabledLanguages();
    load
      .then((items) => {
        if (current) setLanguages(items);
      })
      .catch(() => {
        if (current) message.error('语言列表加载失败');
      });
    return () => {
      current = false;
    };
  }, [access.canManageLanguages, message]);

  const openEditModal = async (template: TextTemplate, culture?: string) => {
    const request = ++contentRequest.current;
    setLoading(true);
    try {
      const data = await getTextTemplateContent(template.name, culture);
      if (request !== contentRequest.current) return;
      setEditingTemplate({ ...template, ...data });
      setEditContent(data.content || '');
      setSelectedCulture(culture);
    } catch {
      if (request === contentRequest.current) message.error('加载模板内容失败');
    } finally {
      if (request === contentRequest.current) setLoading(false);
    }
  };

  const dirty = editContent !== (editingTemplate?.content ?? '');
  const leaveEditor = (next: () => void) => {
    if (loading) return;
    if (!dirty) return next();
    modal.confirm({
      title: '放弃未保存的模板修改？',
      content: '离开后将丢失本次输入。',
      okText: '放弃修改',
      cancelText: '继续编辑',
      okButtonProps: { danger: true },
      focusable: { autoFocusButton: 'cancel' },
      onOk: next,
    });
  };
  const closeTemplate = () => leaveEditor(() => setEditingTemplate(null));

  const handleSave = async () => {
    if (!editingTemplate || !canEdit(editingTemplate) || loading) return;

    setLoading(true);
    try {
      await updateTextTemplate({
        name: editingTemplate.name,
        content: editContent,
        cultureName: selectedCulture,
      });
      message.success('已保存');
      setEditingTemplate(null);
      grid.refresh();
    } catch (error: any) {
      message.error(error?.data?.error?.message || '保存失败');
    } finally {
      setLoading(false);
    }
  };

  const handleRestore = async (template: TextTemplate, culture?: string) => {
    if (loading || !access.canUpdateTextTemplates) return;
    setLoading(true);
    try {
      await restoreTextTemplate({
        name: template.name,
        cultureName: culture,
      });
      message.success('已恢复默认');
      setEditingTemplate(null);
      grid.refresh();
    } catch (error: any) {
      message.error(error?.data?.error?.message || '恢复默认失败');
    } finally {
      setLoading(false);
    }
  };

  const cultureOptions = [
    { label: '默认内容（不限语言）', value: '' },
    ...languages.map((lang) => ({
      label: lang.displayName || lang.cultureName,
      value: lang.cultureName,
    })),
  ];
  const restoreScope = selectedCulture
    ? cultureOptions.find((option) => option.value === selectedCulture)
        ?.label || selectedCulture
    : '全部语言';
  const templateTitle = editingTemplate?.displayName || editingTemplate?.name;
  const confirmRestore = () => {
    if (!editingTemplate || loading) return;
    modal.confirm({
      title: `恢复「${templateTitle}」的${restoreScope}？`,
      content: (
        <>
          <p>
            {owner}将移除
            {selectedCulture
              ? `「${restoreScope}」的覆盖内容，其他语言保持不变。`
              : '默认内容及所有语言的覆盖记录。'}
          </p>
          {dirty && <p>未保存的修改也会丢失。</p>}
        </>
      ),
      okText: `恢复${restoreScope}`,
      okButtonProps: { danger: true },
      cancelText: '取消',
      focusable: { autoFocusButton: 'cancel' },
      onOk: () => handleRestore(editingTemplate, selectedCulture),
    });
  };

  const columns: ProColumns<TextTemplate>[] = [
    {
      sorter: true,
      title: '模板',
      dataIndex: 'displayName',
      render: (_, row) => (
        <div style={{ whiteSpace: 'normal', overflowWrap: 'anywhere' }}>
          {row.displayName || row.name}
          {row.displayName && (
            <Typography.Paragraph
              type="secondary"
              style={{ margin: 0 }}
              ellipsis={{ rows: 1, tooltip: row.name }}
            >
              {row.name}
            </Typography.Paragraph>
          )}
        </div>
      ),
    },
    { title: '模板编码', dataIndex: 'name', hideInTable: true },
    {
      title: '布局',
      dataIndex: 'isLayout',
      hideInTable: true,
      valueEnum: { true: '是', false: '否' },
    },
    {
      title: '沙箱',
      dataIndex: 'isSandboxed',
      hideInTable: true,
      valueEnum: { true: '是', false: '否' },
    },
    {
      title: '操作',
      valueType: 'option',
      width: 76,
      render: (_, record) => (
        <Button
          type="link"
          size="small"
          disabled={loading}
          onClick={() => openEditModal(record)}
        >
          {canEdit(record) ? '编辑' : '查看'}
        </Button>
      ),
    },
  ];
  const grid = useProQuery<TextTemplate>(queryTextTemplates, {
    name: '文本模板',
    remember: true,
    columns,
    kinds: { isLayout: 'boolean', isSandboxed: 'boolean' },
  });

  return (
    <PageContainer>
      <div className="admin-table-toolbar">{grid.searchBox}</div>
      <ProTable<TextTemplate>
        {...listDefaults}
        scroll={undefined}
        tableLayout="fixed"
        aria-label="文本模板"
        rowKey={(data) => data.name}
        columns={columns}
        {...grid.queryProps}
      />

      <Modal
        title={`${canEdit(editingTemplate) ? '编辑模板' : '查看模板'} · ${templateTitle ?? ''}`}
        open={!!editingTemplate}
        destroyOnHidden
        onCancel={closeTemplate}
        width={800}
        footer={[
          <Button key="cancel" disabled={loading} onClick={closeTemplate}>
            关闭
          </Button>,
          canEdit(editingTemplate) && (
            <Button
              key="save"
              type="primary"
              loading={loading}
              onClick={handleSave}
            >
              保存
            </Button>
          ),
        ]}
      >
        {editingTemplate?.isSandboxed === false && (
          <Alert
            type="warning"
            showIcon
            title="非沙箱模板警告"
            description="此模板使用非沙箱渲染引擎，可以执行任意代码。编辑此模板需要特殊权限，请谨慎操作。"
            style={{ marginBottom: 16 }}
          />
        )}

        <Typography.Paragraph type="secondary">
          {owner} · {editingTemplate?.isLayout ? '布局模板' : '内容模板'} ·{' '}
          {editingTemplate?.isSandboxed ? '沙箱' : '非沙箱'}
          <br />
          <Typography.Text copyable>{editingTemplate?.name}</Typography.Text>
        </Typography.Paragraph>
        <div style={{ marginBottom: 16 }}>
          <label htmlFor="template-culture" style={{ marginRight: 8 }}>
            语言
          </label>
          <Select
            id="template-culture"
            style={{ width: 200 }}
            disabled={loading}
            value={selectedCulture || ''}
            onChange={(value) => {
              const culture = value || undefined;
              if (editingTemplate && culture !== selectedCulture) {
                leaveEditor(() => void openEditModal(editingTemplate, culture));
              }
            }}
            options={cultureOptions}
          />
        </div>

        <Input.TextArea
          aria-label="模板内容"
          rows={16}
          value={editContent}
          onChange={(e) => setEditContent(e.target.value)}
          style={{ fontFamily: 'monospace' }}
          readOnly={loading || !canEdit(editingTemplate)}
        />

        {access.canUpdateTextTemplates && (
          <details style={{ marginTop: 12 }}>
            <summary style={{ cursor: 'pointer' }}>恢复系统默认内容</summary>
            <Button
              type="link"
              danger
              disabled={loading}
              onClick={confirmRestore}
            >
              恢复{restoreScope}
            </Button>
          </details>
        )}
      </Modal>
    </PageContainer>
  );
};

export default TextTemplatesPage;

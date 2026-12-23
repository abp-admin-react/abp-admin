import { PlusOutlined } from '@ant-design/icons';
import {
  ModalForm,
  PageContainer,
  type ProColumns,
  ProFormSelect,
  ProFormSwitch,
  ProFormText,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess } from '@umijs/max';
import { App, Button, Popconfirm, Tag } from 'antd';
import type React from 'react';
import { useState } from 'react';
import {
  createLanguage,
  deleteLanguage,
  type Language,
  type LanguageData,
  type LanguageUpdate,
  queryLanguages,
  setDefaultLanguage,
  updateLanguage,
} from '@/abp/localizationAdmin';
import RowActions from '@/components/table/RowActions';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { useMenuPaths } from '@/hooks/useMenuPaths';

import FrameworkConfiguration from '@/pages/settings/FrameworkConfiguration';

const cultureOptions = [
  { label: '中文（简体）', value: 'zh-Hans' },
  { label: '中文（繁体）', value: 'zh-Hant' },
  { label: 'English', value: 'en' },
  { label: 'English (United States)', value: 'en-US' },
  { label: 'English (United Kingdom)', value: 'en-GB' },
  { label: '日本語', value: 'ja' },
  { label: '한국어', value: 'ko' },
  { label: 'Français', value: 'fr' },
  { label: 'Deutsch', value: 'de' },
  { label: 'Español', value: 'es' },
  { label: 'Русский', value: 'ru' },
  { label: 'العربية', value: 'ar' },
  { label: 'Português', value: 'pt' },
  { label: 'Italiano', value: 'it' },
  { label: 'Nederlands', value: 'nl' },
  { label: 'Polski', value: 'pl' },
  { label: 'Türkçe', value: 'tr' },
  { label: 'Tiếng Việt', value: 'vi' },
  { label: 'ไทย', value: 'th' },
  { label: 'हिन्दी', value: 'hi' },
];

const LanguagesPage: React.FC<{ configurationEntry?: React.ReactNode }> = ({
  configurationEntry,
}) => {
  const { message } = App.useApp();
  const [createModalOpen, setCreateModalOpen] = useState(false);
  const [editModalOpen, setEditModalOpen] = useState(false);
  const [currentRecord, setCurrentRecord] = useState<Language>();
  const access = useAccess();
  const textsPath = '/administration/localization/texts';
  const paths = useMenuPaths();
  const canTranslate = access.canManageLanguageTexts && paths.has(textsPath);

  const handleCreate = async (values: LanguageData) => {
    try {
      await createLanguage(values);
      message.success('创建成功');
      setCreateModalOpen(false);
      grid.refresh();
      return true;
    } catch (e: any) {
      message.error(e?.response?.data?.error?.message || '创建失败');
      return false;
    }
  };

  const handleUpdate = async (values: LanguageUpdate) => {
    if (!currentRecord?.id) return false;
    try {
      await updateLanguage(currentRecord.id, values);
      message.success('更新成功');
      setEditModalOpen(false);
      setCurrentRecord(undefined);
      grid.refresh();
      return true;
    } catch (e: any) {
      message.error(e?.response?.data?.error?.message || '更新失败');
      return false;
    }
  };

  const handleDelete = async (id: string) => {
    try {
      await deleteLanguage(id);
      message.success('删除成功');
      grid.refresh();
    } catch (e: any) {
      message.error(e?.response?.data?.error?.message || '删除失败');
    }
  };

  const handleSetAsDefault = async (id: string) => {
    try {
      await setDefaultLanguage(id);
      message.success('设置默认语言成功');
      grid.refresh();
    } catch (e: any) {
      message.error(e?.response?.data?.error?.message || '设置失败');
    }
  };

  const columns: ProColumns<Language>[] = [
    {
      sorter: true,
      title: '语言',
      dataIndex: 'displayName',
      ellipsis: true,
      render: (_, row) => (
        <>
          {row.displayName}
          <br />
          <small>
            {row.cultureName}
            {row.uiCultureName && row.uiCultureName !== row.cultureName
              ? ` / ${row.uiCultureName}`
              : ''}
          </small>
        </>
      ),
    },
    { title: '语言代码', dataIndex: 'cultureName', hideInTable: true },
    { title: '界面语言代码', dataIndex: 'uiCultureName', hideInTable: true },
    { title: '旗标', dataIndex: 'flagIcon', hideInTable: true },
    {
      sorter: true,
      title: '状态',
      width: 86,
      dataIndex: 'isEnabled',
      render: (_, record) => (
        <Tag color={record.isEnabled ? 'green' : 'red'}>
          {record.isEnabled ? '启用' : '禁用'}
        </Tag>
      ),
    },
    {
      sorter: true,
      title: '默认',
      width: 80,
      dataIndex: 'isDefault',
      render: (_, record) =>
        record.isDefault ? <Tag color="blue">默认</Tag> : null,
    },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      width: canTranslate ? 205 : 152,
      render: (_, record) => (
        <RowActions name={record.displayName ?? ''}>
          {[
            canTranslate && record.isEnabled && (
              <Link
                key="translate"
                to={`${textsPath}?culture=${encodeURIComponent(record.cultureName)}`}
              >
                翻译此语言
              </Link>
            ),
            access.canUpdateLanguages && (
              <Button
                type="link"
                size="small"
                key="edit"
                onClick={() => {
                  setCurrentRecord(record);
                  setEditModalOpen(true);
                }}
              >
                编辑
              </Button>
            ),
            access.canChangeDefaultLanguage &&
              !record.isDefault &&
              record.isEnabled && (
                <Button
                  type="link"
                  size="small"
                  key="default"
                  onClick={() => {
                    if (record.id) handleSetAsDefault(record.id);
                  }}
                >
                  设为默认
                </Button>
              ),
            access.canDeleteLanguages && !record.isDefault && (
              <Popconfirm
                key="delete"
                title="确定删除此语言？"
                onConfirm={() => {
                  if (record.id) handleDelete(record.id);
                }}
              >
                <Button type="link" size="small" danger>
                  删除
                </Button>
              </Popconfirm>
            ),
          ]}
        </RowActions>
      ),
    },
  ];
  const grid = useProQuery<Language>(queryLanguages, {
    name: '语言',
    remember: true,
    columns,
    kinds: { isEnabled: 'boolean', isDefault: 'boolean' },
  });

  return (
    <PageContainer title="语言管理" extra={configurationEntry}>
      <div className="admin-table-toolbar">
        {grid.searchBox}
        {access.canCreateLanguages && (
          <Button
            type="primary"
            icon={<PlusOutlined />}
            onClick={() => setCreateModalOpen(true)}
          >
            新增语言
          </Button>
        )}
      </div>
      <ProTable<Language>
        {...listDefaults}
        aria-label="语言"
        rowKey="id"
        columns={columns}
        {...grid.queryProps}
      />

      <ModalForm
        title="新增语言"
        open={createModalOpen}
        onOpenChange={setCreateModalOpen}
        onFinish={handleCreate}
        modalProps={{ destroyOnHidden: true }}
      >
        <ProFormSelect
          name="cultureName"
          label="Culture Name"
          options={cultureOptions}
          rules={[{ required: true, message: '请选择 Culture' }]}
          placeholder="选择 .NET 标准 Culture"
        />
        <ProFormSelect
          name="uiCultureName"
          label="UI Culture Name"
          options={cultureOptions}
          rules={[{ required: true, message: '请选择 UI Culture' }]}
          placeholder="选择 UI Culture"
        />
        <ProFormText
          name="displayName"
          label="显示名"
          rules={[{ required: true, message: '请输入显示名' }]}
          placeholder="如：中文（简体）"
        />
        <ProFormText name="flagIcon" label="旗标图标" placeholder="如：cn" />
        <ProFormSwitch name="isEnabled" label="启用" initialValue={true} />
      </ModalForm>

      <ModalForm
        title="编辑语言"
        open={editModalOpen}
        onOpenChange={(open) => {
          setEditModalOpen(open);
          if (!open) setCurrentRecord(undefined);
        }}
        onFinish={handleUpdate}
        modalProps={{ destroyOnHidden: true }}
        initialValues={currentRecord}
      >
        <ProFormText name="cultureName" label="Culture Name" disabled />
        <ProFormText name="uiCultureName" label="UI Culture Name" disabled />
        <ProFormText
          name="displayName"
          label="显示名"
          rules={[{ required: true, message: '请输入显示名' }]}
        />
        <ProFormText name="flagIcon" label="旗标图标" />
        <ProFormSwitch
          name="isEnabled"
          label="启用"
          disabled={currentRecord?.isDefault}
        />
        {currentRecord?.isDefault && (
          <div
            style={{
              color: '#999',
              fontSize: 12,
              marginTop: -16,
              marginBottom: 16,
            }}
          >
            默认语言不能禁用
          </div>
        )}
      </ModalForm>
    </PageContainer>
  );
};

export default function Page() {
  return (
    <FrameworkConfiguration owner="timezone">
      {(configurationEntry) => (
        <LanguagesPage configurationEntry={configurationEntry} />
      )}
    </FrameworkConfiguration>
  );
}

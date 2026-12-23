import {
  ModalForm,
  PageContainer,
  type ProColumns,
  ProFormText,
  ProFormTextArea,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import { App, Button, Popconfirm } from 'antd';
import type React from 'react';
import {
  createOpenIddictScope,
  deleteOpenIddictScope,
  type OpenIddictScopeDto,
  queryOpenIddictScopes,
  updateOpenIddictScope,
} from '@/abp/openIddictApplications';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

type ScopeFormValues = {
  name: string;
  displayName?: string;
  description?: string;
  resources?: string;
};

const ScopeFormFields: React.FC = () => (
  <>
    <ProFormText name="name" label="名称" rules={[{ required: true }]} />
    <ProFormText name="displayName" label="显示名" />
    <ProFormTextArea name="description" label="说明" />
    <ProFormTextArea name="resources" label="Resources" />
  </>
);

const ScopesPage: React.FC = () => {
  const { message } = App.useApp();
  const access = useAccess();
  const columns: ProColumns<OpenIddictScopeDto>[] = [
    { sorter: true, title: '名称', dataIndex: 'name' },
    { sorter: true, title: '显示名', dataIndex: 'displayName' },
    { sorter: true, title: '说明', dataIndex: 'description' },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      render: (_, record) => [
        ...(access.canUpdateOpenIddictScope
          ? [
              <ModalForm<ScopeFormValues>
                key="edit"
                title="编辑范围"
                trigger={
                  <Button type="link" size="small" style={{ paddingInline: 0 }}>
                    编辑
                  </Button>
                }
                initialValues={record}
                onFinish={async (values) => {
                  await updateOpenIddictScope(record.id, values);
                  message.success('已更新');
                  grid.refresh();
                  return true;
                }}
              >
                <ScopeFormFields />
              </ModalForm>,
            ]
          : []),
        ...(access.canDeleteOpenIddictScope
          ? [
              <Popconfirm
                key="delete"
                title="确认删除？"
                onConfirm={async () => {
                  await deleteOpenIddictScope(record.id);
                  message.success('已删除');
                  grid.refresh();
                }}
              >
                <Button
                  type="link"
                  size="small"
                  style={{ paddingInline: 0 }}
                  danger
                >
                  删除
                </Button>
              </Popconfirm>,
            ]
          : []),
      ],
    },
  ];
  const grid = useProQuery<OpenIddictScopeDto>(queryOpenIddictScopes, {
    name: '作用域',
    remember: true,
    columns,
  });

  return (
    <PageContainer>
      <div className="admin-table-toolbar">
        {grid.searchBox}
        {access.canCreateOpenIddictScope && (
          <ModalForm<ScopeFormValues>
            title="新建范围"
            trigger={<Button type="primary">新建</Button>}
            onFinish={async (values) => {
              await createOpenIddictScope(values);
              message.success('已创建');
              grid.refresh();
              return true;
            }}
          >
            <ScopeFormFields />
          </ModalForm>
        )}
      </div>
      <ProTable<OpenIddictScopeDto>
        {...listDefaults}
        aria-label="作用域"
        rowKey="id"
        columns={columns}
        pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
        {...grid.queryProps}
      />
    </PageContainer>
  );
};

export default ScopesPage;

import {
  ModalForm,
  PageContainer,
  type ProColumns,
  ProFormSelect,
  ProFormSwitch,
  ProFormText,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import { App, Button, Popconfirm } from 'antd';
import React from 'react';
import {
  type ClaimTypeDto,
  createClaimType,
  deleteClaimType,
  queryClaimTypes,
  updateClaimType,
} from '@/abp/identityAdmin';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

const ClaimTypesPage: React.FC = () => {
  const { message } = App.useApp();
  const access = useAccess();
  const columns: ProColumns<ClaimTypeDto>[] = [
    { sorter: true, title: '名称', dataIndex: 'name' },
    {
      sorter: true,
      title: '说明',
      dataIndex: 'description',
      ellipsis: true,
    },
    {
      sorter: true,
      title: '必填',
      dataIndex: 'required',
      valueEnum: { true: { text: '是' }, false: { text: '否' } },
    },
    {
      sorter: true,
      title: '静态',
      dataIndex: 'isStatic',
      valueEnum: { true: { text: '是' }, false: { text: '否' } },
    },
    { sorter: true, title: '正则', dataIndex: 'regex' },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      render: (_, record) => [
        !record.isStatic && access.canUpdateClaimTypes && (
          <ModalForm
            key="edit"
            title="编辑身份属性类型"
            trigger={
              <Button type="link" size="small" style={{ paddingInline: 0 }}>
                编辑
              </Button>
            }
            initialValues={record}
            onFinish={async (values) => {
              await updateClaimType(record.id, {
                ...values,
                name: record.name,
                valueType: record.valueType,
              });
              message.success('已更新');
              grid.refresh();
              return true;
            }}
          >
            <ProFormText name="name" label="名称" disabled />
            <ProFormSwitch name="required" label="必填" />
            <ProFormText name="regex" label="正则" />
            <ProFormText name="description" label="说明" />
          </ModalForm>
        ),
        !record.isStatic && access.canDeleteClaimTypes && (
          <Popconfirm
            key="delete"
            title="确认删除？"
            onConfirm={async () => {
              await deleteClaimType(record.id);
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
          </Popconfirm>
        ),
      ],
    },
  ];

  const grid = useProQuery<ClaimTypeDto>(queryClaimTypes, {
    name: '身份属性类型',
    remember: true,
    columns,
    kinds: { required: 'boolean', isStatic: 'boolean' },
  });

  return (
    <PageContainer title="用户身份属性">
      <div className="admin-table-toolbar">
        {grid.searchBox}
        {access.canCreateClaimTypes ? (
          <ModalForm
            key="create"
            title="新建身份属性类型"
            trigger={<Button type="primary">新建</Button>}
            onFinish={async (values) => {
              await createClaimType(values as { name: string });
              message.success('已创建');
              grid.refresh();
              return true;
            }}
          >
            <ProFormText
              name="name"
              label="名称"
              rules={[{ required: true }]}
            />
            <ProFormSelect
              name="valueType"
              label="值类型"
              initialValue={0}
              options={[
                { label: 'String', value: 0 },
                { label: 'Int', value: 1 },
                { label: 'Boolean', value: 2 },
                { label: 'DateTime', value: 3 },
              ]}
            />
            <ProFormSwitch name="required" label="必填" />
            <ProFormText name="regex" label="正则" />
            <ProFormText name="description" label="说明" />
          </ModalForm>
        ) : (
          <React.Fragment key="create-placeholder" />
        )}
      </div>
      <ProTable<ClaimTypeDto>
        {...listDefaults}
        aria-label="身份属性类型"
        rowKey="id"
        columns={columns}
        pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
        {...grid.queryProps}
      />
    </PageContainer>
  );
};

export default ClaimTypesPage;

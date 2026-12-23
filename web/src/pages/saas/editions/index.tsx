import {
  ModalForm,
  PageContainer,
  type ProColumns,
  ProFormSelect,
  ProFormText,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import { Alert, App, Button } from 'antd';
import React, { useState } from 'react';
import {
  createEdition,
  deleteEdition,
  getAllEditions,
  getEditionTenantCount,
  queryEditions,
  updateEdition,
} from '@/abp/proModules';
import FeatureModal from '@/components/FeatureModal';
import RowActions from '@/components/table/RowActions';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

type EditionItem = { id: string; displayName: string };

const EditionsPage: React.FC = () => {
  const { message } = App.useApp();
  const access = useAccess();
  const [featureTarget, setFeatureTarget] = useState<EditionItem>();
  React.useEffect(() => {
    if (!access.canManageEditionFeatures) setFeatureTarget(undefined);
  }, [access.canManageEditionFeatures]);

  const columns: ProColumns<EditionItem>[] = [
    { sorter: true, title: '名称', dataIndex: 'displayName', search: false },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      width: 174,
      render: (_, record) => (
        <RowActions name={record.displayName ?? ''}>
          {[
            access.canManageEditionFeatures ? (
              <Button
                type="link"
                size="small"
                key="features"
                onClick={() => setFeatureTarget(record)}
              >
                功能配置
              </Button>
            ) : null,
            access.canUpdateEditions ? (
              <ModalForm
                key="edit"
                title="编辑版本"
                trigger={
                  <Button type="link" size="small">
                    编辑
                  </Button>
                }
                initialValues={record}
                onFinish={async (values) => {
                  await updateEdition(record.id, {
                    displayName: values.displayName,
                  });
                  message.success('已更新');
                  grid.refresh();
                  return true;
                }}
              >
                <ProFormText
                  name="displayName"
                  label="名称"
                  rules={[{ required: true }]}
                />
              </ModalForm>
            ) : null,
            access.canDeleteEditions ? (
              <DeleteEditionForm
                key="delete"
                record={record}
                onSuccess={() => grid.refresh()}
              />
            ) : null,
          ]}
        </RowActions>
      ),
    },
  ];

  const grid = useProQuery<EditionItem>(queryEditions, {
    name: '版本',
    remember: true,
    columns,
  });

  return (
    <PageContainer
      title="租户功能版本"
      content="版本定义一组租户共用的功能。仅为某个租户调整时，请在租户详情中设置。"
    >
      <div className="admin-table-toolbar">
        {grid.searchBox}
        {access.canCreateEditions && (
          <ModalForm
            title="新建版本"
            trigger={<Button type="primary">新建</Button>}
            onFinish={async (values) => {
              await createEdition({ displayName: values.displayName });
              message.success('已创建');
              grid.refresh();
              return true;
            }}
          >
            <ProFormText
              name="displayName"
              label="名称"
              rules={[{ required: true }]}
            />
          </ModalForm>
        )}
      </div>
      <ProTable<EditionItem>
        {...listDefaults}
        aria-label="版本"
        rowKey="id"
        columns={columns}
        pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
        {...grid.queryProps}
      />

      <FeatureModal
        open={!!featureTarget && access.canManageEditionFeatures}
        title={`功能 - ${featureTarget?.displayName || ''}`}
        providerName="E"
        providerKey={
          access.canManageEditionFeatures ? featureTarget?.id : undefined
        }
        onClose={() => setFeatureTarget(undefined)}
      />
    </PageContainer>
  );
};

const DeleteEditionForm: React.FC<{
  record: EditionItem;
  onSuccess: () => void;
}> = ({ record, onSuccess }) => {
  const { message } = App.useApp();
  const [open, setOpen] = useState(false);
  const [tenantCount, setTenantCount] = useState<number>();
  const [editions, setEditions] = useState<EditionItem[]>([]);

  return (
    <ModalForm
      title={`删除版本 - ${record.displayName}`}
      trigger={
        <Button type="link" size="small" danger>
          删除
        </Button>
      }
      open={open}
      onOpenChange={(next) => {
        setOpen(next);
        if (!next) setTenantCount(undefined);
      }}
      modalProps={{ destroyOnHidden: true }}
      submitter={{
        searchConfig: { submitText: '确认删除' },
        submitButtonProps: { disabled: tenantCount === undefined },
      }}
      request={async () => {
        const [count, result] = await Promise.all([
          getEditionTenantCount(record.id),
          getAllEditions(),
        ]);
        setTenantCount(count);
        setEditions(
          (result.items ?? []).filter((item) => item.id !== record.id),
        );
        return { moveTenantsToEditionId: undefined };
      }}
      onFinish={async (values) => {
        if (tenantCount === undefined) return false;
        await deleteEdition(
          record.id,
          values.moveTenantsToEditionId || undefined,
        );
        message.success('已删除');
        onSuccess();
        return true;
      }}
    >
      <Alert
        type="warning"
        showIcon
        style={{ marginBottom: 16 }}
        title={
          tenantCount === undefined
            ? '等待加载该版本的租户和可迁移版本。'
            : tenantCount > 0
              ? `该版本下有 ${tenantCount} 个租户，删除前请确认它们的去向。`
              : '该版本下没有租户。'
        }
      />
      <ProFormSelect
        name="moveTenantsToEditionId"
        label="将其租户迁移至"
        allowClear
        placeholder="留空则清空这些租户的版本分配"
        options={editions.map((item) => ({
          label: item.displayName,
          value: item.id,
        }))}
      />
    </ModalForm>
  );
};

export default EditionsPage;

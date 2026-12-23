import { PlusOutlined } from '@ant-design/icons';
import {
  ModalForm,
  PageContainer,
  type ProColumns,
  ProFormText,
  ProFormTextArea,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import { Alert, App, Button, Popconfirm, Tree, Typography } from 'antd';
import type { DataNode } from 'antd/es/tree';
import type React from 'react';
import { useRef, useState } from 'react';
import { toMenuIcon as iconOf } from '@/abp/menuIcons';
import type { MenuTreeDto } from '@/abp/menus';
import {
  createTenantPackage,
  deleteTenantPackage,
  getPackageMenuSelection,
  queryTenantPackages,
  type TenantPackageDto,
  updatePackageMenuSelection,
  updateTenantPackage,
} from '@/abp/tenantPackages';
import RowActions from '@/components/table/RowActions';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

import { tenantPackageOptionsKey } from '@/pages/tenants/hooks/useTenantPackageOptions';
import { queryClient } from '@/queryClient';

type EditTarget = { mode: 'create' } | { mode: 'edit'; row: TenantPackageDto };

function toTreeData(nodes: MenuTreeDto[]): DataNode[] {
  return nodes.map((node) => ({
    title: node.title + (node.path ? `（${node.path}）` : ''),
    key: node.id,
    icon: iconOf(node.icon),
    children: toTreeData(node.children),
  }));
}

function checkedLeaves(
  nodes: DataNode[],
  selected: ReadonlySet<string>,
): string[] {
  return nodes.flatMap(({ key, children }) => {
    if (children?.length) return checkedLeaves(children, selected);
    return selected.has(String(key)) ? [String(key)] : [];
  });
}

const TenantPackagePage: React.FC = () => {
  const { message } = App.useApp();
  const access = useAccess();
  const [editTarget, setEditTarget] = useState<EditTarget>();
  const [menuTarget, setMenuTarget] = useState<TenantPackageDto>();
  const [menuTree, setMenuTree] = useState<DataNode[]>([]);
  const [checkedKeys, setCheckedKeys] = useState<string[]>([]);
  const [menuLoading, setMenuLoading] = useState(false);
  const [menuReady, setMenuReady] = useState(false);
  const menuRequest = useRef(0);

  function refreshPackages() {
    void queryClient.invalidateQueries({ queryKey: tenantPackageOptionsKey });
    grid.refresh();
  }

  const openMenuModal = async (row: TenantPackageDto) => {
    const request = ++menuRequest.current;
    setMenuTarget(row);
    setMenuLoading(true);
    setMenuReady(false);
    setMenuTree([]);
    setCheckedKeys([]);
    try {
      const selection = await getPackageMenuSelection(row.id);
      if (request !== menuRequest.current) return;
      setMenuTree(toTreeData(selection.tree));
      setCheckedKeys(selection.checkedMenuIds);
      setMenuReady(true);
    } catch {} finally {
      if (request === menuRequest.current) setMenuLoading(false);
    }
  };

  const saveMenus = async () => {
    if (!menuTarget || !menuReady || !access.canUpdateTenantPackages)
      return false;
    await updatePackageMenuSelection(menuTarget.id, checkedKeys);
    message.success('套餐菜单已保存');
    setMenuTarget(undefined);
    refreshPackages();
    return true;
  };

  const columns: ProColumns<TenantPackageDto>[] = [
    { sorter: true, title: '套餐名', dataIndex: 'name' },
    { sorter: true, title: '菜单数', dataIndex: 'menuCount', width: 90 },
    { sorter: true, title: '备注', dataIndex: 'remark', ellipsis: true },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      width: 174,
      render: (_, record) => (
        <RowActions name={record.name ?? ''}>
          {[
            <Button
              type="link"
              size="small"
              key="menus"
              onClick={() => void openMenuModal(record)}
            >
              {access.canUpdateTenantPackages ? '菜单配置' : '查看菜单'}
            </Button>,
            access.canUpdateTenantPackages ? (
              <Button
                type="link"
                size="small"
                key="edit"
                onClick={() => setEditTarget({ mode: 'edit', row: record })}
              >
                编辑
              </Button>
            ) : null,

            access.canDeleteTenantPackages ? (
              <Popconfirm
                key="delete"
                title="确认删除该套餐？已应用过的租户不受影响。"
                onConfirm={async () => {
                  await deleteTenantPackage(record.id);
                  message.success('套餐已删除');
                  refreshPackages();
                }}
              >
                <Button type="link" size="small" danger>
                  删除
                </Button>
              </Popconfirm>
            ) : null,
          ]}
        </RowActions>
      ),
    },
  ];

  const grid = useProQuery<TenantPackageDto>(queryTenantPackages, {
    name: '租户套餐',
    remember: true,
    columns,
    kinds: { menuCount: 'number' },
  });

  return (
    <PageContainer title="租户菜单套餐">
      <strong>{'租户套餐'}</strong>
      <div className="admin-table-toolbar">
        {grid.searchBox}
        {[
          access.canCreateTenantPackages ? (
            <Button
              key="create"
              type="primary"
              icon={<PlusOutlined />}
              onClick={() => setEditTarget({ mode: 'create' })}
            >
              新增套餐
            </Button>
          ) : null,
        ].filter(Boolean)}
      </div>
      <ProTable<TenantPackageDto>
        {...listDefaults}
        aria-label="租户套餐"
        rowKey="id"
        columns={columns}
        pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
        {...grid.queryProps}
      />

      <ModalForm
        title={
          editTarget?.mode === 'edit'
            ? `编辑套餐 - ${editTarget.row.name}`
            : '新增套餐'
        }
        width={460}
        open={!!editTarget}
        key={
          editTarget?.mode === 'edit' ? `edit-${editTarget.row.id}` : 'create'
        }
        modalProps={{
          destroyOnHidden: true,
          onCancel: () => setEditTarget(undefined),
        }}
        initialValues={
          editTarget?.mode === 'edit'
            ? {
                name: editTarget.row.name,
                remark: editTarget.row.remark ?? undefined,
              }
            : undefined
        }
        onFinish={async (values: { name: string; remark?: string }) => {
          if (editTarget?.mode === 'edit') {
            await updateTenantPackage(editTarget.row.id, values);
            message.success('套餐已更新');
          } else {
            await createTenantPackage(values);
            message.success('套餐已创建，接下来请配置菜单');
          }
          setEditTarget(undefined);
          refreshPackages();
          return true;
        }}
      >
        <ProFormText
          name="name"
          label="套餐名"
          rules={[{ required: true, message: '请输入套餐名' }]}
        />
        <ProFormTextArea name="remark" label="备注" fieldProps={{ rows: 2 }} />
      </ModalForm>

      <ModalForm
        title={`${access.canUpdateTenantPackages ? '菜单配置' : '查看菜单'} - ${menuTarget?.name ?? ''}`}
        width={560}
        open={!!menuTarget}
        key={menuTarget?.id}
        loading={menuLoading}
        modalProps={{
          destroyOnHidden: true,
          onCancel: () => {
            menuRequest.current++;
            setMenuTarget(undefined);
          },
        }}
        onFinish={saveMenus}
        submitter={
          access.canUpdateTenantPackages
            ? {
                searchConfig: { submitText: '保存' },
                submitButtonProps: { disabled: !menuReady },
              }
            : false
        }
      >
        <Typography.Paragraph type="secondary">
          保存仅更新套餐。应用时用所选菜单和上级目录重置租户菜单，保留角色授权。
        </Typography.Paragraph>
        {!menuReady && !menuLoading && (
          <Alert
            title="加载菜单失败"
            type="error"
            showIcon
            action={
              menuTarget && (
                <Button onClick={() => void openMenuModal(menuTarget)}>
                  重试
                </Button>
              )
            }
          />
        )}
        {menuReady && (
          <Tree
            checkable
            disabled={!access.canUpdateTenantPackages}
            showIcon
            treeData={menuTree}
            checkedKeys={checkedLeaves(menuTree, new Set(checkedKeys))}
            onCheck={(keys, info) => {
              const all = [
                ...(keys as React.Key[]),
                ...((info.halfCheckedKeys ?? []) as React.Key[]),
              ].map(String);
              setCheckedKeys(all);
            }}
            defaultExpandAll
            selectable={false}
            style={{ maxHeight: 420, overflow: 'auto' }}
          />
        )}
      </ModalForm>
    </PageContainer>
  );
};

export default TenantPackagePage;

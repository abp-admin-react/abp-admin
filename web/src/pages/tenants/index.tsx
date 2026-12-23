import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess, useModel } from '@umijs/max';
import {
  App,
  Button,
  Descriptions,
  Drawer,
  Flex,
  Popconfirm,
  Tag,
  Tooltip,
  Typography,
} from 'antd';
import React, { useState } from 'react';
import { getAllEditions } from '@/abp/proModules';
import { deleteTenant, queryTenants } from '@/abp/tenants';
import type { TenantDto } from '@/abp/types';
import FeatureModal from '@/components/FeatureModal';
import RowActions from '@/components/table/RowActions';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { useDictionary } from '@/hooks/useDictionary';
import FrameworkConfiguration from '@/pages/settings/FrameworkConfiguration';
import { formatForDisplay } from '@/utils/time';
import ConnectionStringDrawer from './ConnectionStringDrawer';
import ApplyPackageModal from './components/ApplyPackageModal';
import CreateTenantModal from './components/CreateTenantModal';
import EditTenantModal, {
  ACTIVATION_STATES,
} from './components/EditTenantModal';
import ImpersonateAction from './components/ImpersonateAction';
import TenantEditionForm from './components/TenantEditionForm';
import { TENANT_PROP } from './constants';

const CONNECTION_STRING_MANAGEMENT_SETTING =
  'AbpAdmin.Saas.EnableTenantBasedConnectionStringManagement';

const localTime = (value?: string | null) =>
  value ? formatForDisplay(value) : '不限期';

const TenantsPage: React.FC<{ configurationEntry?: React.ReactNode }> = ({
  configurationEntry,
}) => {
  const access = useAccess();
  const { message } = App.useApp();
  const { initialState } = useModel('@@initialState');
  const [detail, setDetail] = useState<TenantDto>();
  const [featureTarget, setFeatureTarget] = useState<TenantDto>();
  const activationDict = useDictionary('TenantActivationState');
  const activationByCode = new Map(
    activationDict.items.map((it) => [it.code, it]),
  );

  const reload = () => {
    setDetail(undefined);
    grid.refresh();
  };

  const [editions, setEditions] =
    useState<{ id: string; displayName: string }[]>();
  React.useEffect(() => {
    if (!access.canManageEditions) return;
    let active = true;
    getAllEditions()
      .then((res) => {
        if (active) setEditions(res.items ?? []);
      })
      .catch(() => {
        if (active) message.error('版本列表加载失败，请刷新后再更换版本');
      });
    return () => {
      active = false;
    };
  }, [access.canManageEditions, message]);
  const editionNames = new Map(
    (editions ?? []).map((edition) => [edition.id, edition.displayName]),
  );
  const actorId = initialState?.currentUser?.userid;
  const canApplyPackage =
    !!actorId &&
    !initialState?.currentTenant?.id &&
    access.canUpdateTenants &&
    access.canManageTenantPackages;

  const connectionStringEnabled =
    initialState?.settingValues?.[CONNECTION_STRING_MANAGEMENT_SETTING] !==
    'false';

  const activationTag = (state: number) => {
    const item = activationByCode.get(String(state));
    const fallback = ACTIVATION_STATES[state] ?? ACTIVATION_STATES[0];
    return (
      <Tag color={item?.tagType ?? fallback.color}>
        {item?.displayText ?? fallback.text}
      </Tag>
    );
  };

  const editionName = (row: TenantDto) => {
    const id = row.extraProperties?.[TENANT_PROP.EditionId];
    return id ? (editionNames.get(id) ?? '暂无法核对版本') : '未分配';
  };
  const renewal = (record: TenantDto) =>
    access.canUpdateTenants || (access.canUpdateEditions && editions) ? (
      <TenantEditionForm
        record={record}
        editions={access.canUpdateEditions ? editions : undefined}
        canChangeExpiry={access.canUpdateTenants}
        onSuccess={reload}
      />
    ) : null;
  const columns: ProColumns<TenantDto>[] = [
    {
      sorter: true,
      title: '名称',
      dataIndex: 'name',
      render: (_, record) => (
        <Button
          type="link"
          size="small"
          style={{ paddingInline: 0 }}
          onClick={() => setDetail(record)}
        >
          {record.name}
        </Button>
      ),
    },
    {
      sorter: true,
      title: '租户 ID',
      width: 118,
      dataIndex: 'id',
      render: (_, record) => (
        <Tooltip title={record.id}>
          <Typography.Text
            copyable={{ text: record.id }}
            aria-label={record.id}
          >
            {record.id.slice(0, 8)}…
          </Typography.Text>
        </Tooltip>
      ),
    },
    {
      sorter: true,
      dataIndex: 'edition',
      title: '版本',
      key: 'edition',
      hideInTable: !access.canManageEditions,
      render: (_, record) => editionName(record),
    },
    {
      sorter: true,
      dataIndex: 'package',
      title: '菜单套餐',
      hideInTable: !access.canManageTenantPackages,
      render: (_, record) =>
        record.extraProperties?.[TENANT_PROP.PackageName] ?? '全量菜单',
    },
    {
      sorter: true,
      dataIndex: 'activationState',
      valueEnum: Object.fromEntries(
        Object.entries(ACTIVATION_STATES).map(([code, state]) => [
          code,
          activationByCode.get(code)?.displayText ?? state.text,
        ]),
      ),
      title: '激活状态',
      key: 'activationState',
      render: (_, record) =>
        activationTag(
          Number(record.extraProperties?.[TENANT_PROP.ActivationState] ?? 0),
        ),
    },
    {
      sorter: true,
      dataIndex: 'editionEnd',
      title: '版本到期时间',
      key: 'editionEnd',
      render: (_, record) =>
        localTime(record.extraProperties?.[TENANT_PROP.EditionEndDateUtc]),
    },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      width: 222,
      render: (_, record) => (
        <Flex align="center" gap={4}>
          {renewal(record)}
          <RowActions name={record.name ?? ''}>
            {[
              access.canUpdateTenants ? (
                <EditTenantModal
                  key="edit"
                  record={record}
                  onSuccess={reload}
                />
              ) : null,
              access.canManageTenantFeatures || canApplyPackage ? (
                <Button
                  key="detail"
                  size="small"
                  type="link"
                  onClick={() => setDetail(record)}
                >
                  {access.canManageTenantFeatures && canApplyPackage
                    ? '功能与套餐'
                    : canApplyPackage
                      ? '菜单套餐'
                      : '租户功能'}
                </Button>
              ) : null,
              access.canImpersonateTenants ? (
                <ImpersonateAction key="impersonate" record={record} />
              ) : null,
              access.canManageTenantConnectionStrings &&
              connectionStringEnabled ? (
                <ConnectionStringDrawer
                  key="cs"
                  tenantId={record.id}
                  tenantName={record.name}
                />
              ) : null,
              access.canDeleteTenants ? (
                <Popconfirm
                  key="delete"
                  title={`确认删除租户「${record.name}」？`}
                  onConfirm={async () => {
                    await deleteTenant(record.id);
                    message.success('已删除');
                    reload();
                  }}
                >
                  <Button type="link" size="small" danger>
                    删除
                  </Button>
                </Popconfirm>
              ) : null,
            ]}
          </RowActions>
        </Flex>
      ),
    },
  ];

  const grid = useProQuery<TenantDto>(queryTenants, {
    name: '租户',
    remember: true,
    columns,
    kinds: {
      id: 'uuid',
      edition: 'text',
      activationState: 'number',
      editionEnd: 'date',
    },
  });

  return (
    <PageContainer title="租户" extra={configurationEntry}>
      <div className="admin-table-toolbar">
        {grid.searchBox}
        {access.canCreateTenants && (
          <CreateTenantModal
            canApplyPackage={canApplyPackage}
            editions={access.canUpdateEditions ? editions : undefined}
            onSuccess={reload}
          />
        )}
      </div>
      <ProTable<TenantDto>
        {...listDefaults}
        aria-label="租户"
        rowKey="id"
        columns={columns}
        pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
        {...grid.queryProps}
      />

      {detail && (
        <Drawer
          open
          title={detail.name}
          size={480}
          onClose={() => setDetail(undefined)}
        >
          <Descriptions column={1} bordered size="small">
            <Descriptions.Item label="激活状态">
              {activationTag(
                Number(
                  detail.extraProperties?.[TENANT_PROP.ActivationState] ?? 0,
                ),
              )}
              {Number(detail.extraProperties?.[TENANT_PROP.ActivationState]) ===
                1 &&
                ` 至 ${localTime(detail.extraProperties?.[TENANT_PROP.ActivationEndDate])}`}
            </Descriptions.Item>
            {access.canManageEditions && (
              <Descriptions.Item label="功能版本">
                {editionName(detail)}
              </Descriptions.Item>
            )}
            <Descriptions.Item label="版本到期时间">
              {localTime(
                detail.extraProperties?.[TENANT_PROP.EditionEndDateUtc],
              )}
            </Descriptions.Item>
            {access.canManageTenantPackages && (
              <Descriptions.Item label="菜单来源">
                {detail.extraProperties?.[TENANT_PROP.PackageName] ??
                  '全量菜单'}
              </Descriptions.Item>
            )}
          </Descriptions>
          <Flex wrap align="center" gap={8} style={{ marginTop: 16 }}>
            {access.canUpdateTenants && (
              <EditTenantModal record={detail} onSuccess={reload} />
            )}
            {renewal(detail)}
            {access.canManageTenantFeatures && (
              <Button
                type="link"
                size="small"
                onClick={() => setFeatureTarget(detail)}
              >
                租户功能例外
              </Button>
            )}
            {canApplyPackage && (
              <ApplyPackageModal
                key={`${actorId}:${detail.id}`}
                actorId={actorId}
                record={detail}
                onSuccess={reload}
              />
            )}
          </Flex>
        </Drawer>
      )}
      <FeatureModal
        open={!!featureTarget}
        title={`功能 - ${featureTarget?.name || ''}`}
        providerName="T"
        providerKey={featureTarget?.id}
        onClose={() => setFeatureTarget(undefined)}
      />
    </PageContainer>
  );
};

export default function Page() {
  return (
    <FrameworkConfiguration owner="tenant">
      {(configurationEntry) => (
        <TenantsPage configurationEntry={configurationEntry} />
      )}
    </FrameworkConfiguration>
  );
}

import { DownloadOutlined } from '@ant-design/icons';
import {
  PageContainer,
  type ProColumns,
  ProDescriptions,
  ProTable,
} from '@ant-design/pro-components';
import { useQuery } from '@tanstack/react-query';
import { useAccess, useSearchParams } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  Drawer,
  Input,
  Modal,
  Space,
  Table,
  type TableColumnsType,
  Tag,
  Tooltip,
} from 'antd';
import React, { useState } from 'react';
import type { GridQuery } from '@/abp/gridQuery';
import {
  exportAuditLogs,
  getAuditLog,
  markAuditLogHandled,
  queryAuditLogs,
  unmarkAuditLogHandled,
} from '@/abp/proModules';
import CorrelationIdText from '@/components/CorrelationIdText';
import { localSorter } from '@/components/table/localValues';
import { useLocalRows } from '@/components/table/useLocalRows';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { useDictionary } from '@/hooks/useDictionary';
import { useMenuPaths } from '@/hooks/useMenuPaths';
import FrameworkConfiguration from '@/pages/settings/FrameworkConfiguration';
import { formatForDisplay } from '@/utils/time';
import { changeTypeText } from './changeType';
import PropertyChangesTable, {
  type PropertyChangeRow,
} from './components/PropertyChangesTable';
import EntityChangeHistoryDrawer from './EntityChangeHistoryDrawer';

const AuditLogsPage: React.FC<{
  configurationEntry?: React.ReactNode;
  initialCorrelationId?: string;
}> = ({ configurationEntry, initialCorrelationId }) => {
  const { message } = App.useApp();
  const [propertyTarget, setPropertyTarget] = useState<PropertyChangeRow[]>();
  const [detailId, setDetailId] = useState('');
  const detailQuery = useQuery({
    queryKey: ['audit-log', detailId],
    enabled: !!detailId,
    gcTime: 0,
    retry: false,
    refetchOnWindowFocus: false,
    queryFn: async ({ signal }) => {
      const data = await getAuditLog(detailId, signal);
      signal.throwIfAborted();
      return {
        ...data,
        actions: data.actions?.map((row, key) => ({ ...row, key })),
        entityChanges: data.entityChanges?.map((row, key) => ({ ...row, key })),
      };
    },
  });
  const detail = detailQuery.data;
  const [historyDrawer, setHistoryDrawer] = useState<{
    open: boolean;
    entityTypeFullName?: string;
    entityId?: string;
  }>({ open: false });
  const [exportQuery, setExportQuery] = useState<GridQuery>();
  const [exporting, setExporting] = useState(false);
  const access = useAccess();
  const menuPaths = useMenuPaths();
  const operationsLink =
    access.canManageOperationLogs &&
    menuPaths.has('/administration/operation-logs')
      ? '/administration/operation-logs'
      : undefined;
  const methods = useDictionary('AuditLogHttpMethod');
  React.useEffect(() => {
    if (methods.isError) message.error('加载方法筛选选项失败');
  }, [methods.isError, message]);

  const [handleTarget, setHandleTarget] = useState<API.AuditLogDto>();
  const [handleNote, setHandleNote] = useState('');
  const [handling, setHandling] = useState(false);
  React.useEffect(() => {
    if (!access.canHandleAuditLogErrors) {
      setHandleTarget(undefined);
      setHandleNote('');
    }
  }, [access.canHandleAuditLogErrors]);

  const isAuditLogError = (record: API.AuditLogDto) =>
    (record?.httpStatusCode ?? 0) >= 400 || !!record?.exceptions;

  const renderHandleState = (_: React.ReactNode, record: API.AuditLogDto) => {
    if (record.isHandled) {
      return (
        <Tooltip
          title={`处理人：${record.handledBy ?? '-'}\n时间：${formatForDisplay(record.handledAt)}${
            record.handleNote ? `\n备注：${record.handleNote}` : ''
          }`}
          styles={{ container: { whiteSpace: 'pre-wrap' } }}
        >
          <Tag color="success">已处理</Tag>
        </Tooltip>
      );
    }

    if (isAuditLogError(record)) {
      return <Tag color="error">未处理</Tag>;
    }

    return <Tag>-</Tag>;
  };

  const confirmMarkHandled = async () => {
    if (!access.canHandleAuditLogErrors || !handleTarget?.id) {
      return;
    }
    setHandling(true);
    try {
      await markAuditLogHandled(handleTarget.id, handleNote || undefined);
      message.success('已标记为已处理');
      setHandleTarget(undefined);
      setHandleNote('');
      auditGrid.refresh();
      if (detail?.id === handleTarget.id) {
        await detailQuery.refetch();
      }
    } catch (e) {
      message.error(e instanceof Error ? e.message : '操作失败');
    } finally {
      setHandling(false);
    }
  };

  const handleUnmarkHandled = async (record: API.AuditLogDto) => {
    if (!access.canHandleAuditLogErrors || !record.id) return;
    try {
      await unmarkAuditLogHandled(record.id);
      message.success('已取消已处理标记');
      auditGrid.refresh();
      if (detail?.id === record.id) {
        await detailQuery.refetch();
      }
    } catch (e) {
      message.error(e instanceof Error ? e.message : '操作失败');
    }
  };

  const handleExport = async () => {
    setExporting(true);
    try {
      if (!exportQuery) return;
      const result = await exportAuditLogs({ grid: exportQuery });

      if (result.isQueued) {
        message.info('结果集较大，已转为后台任务，完成后将邮件通知');
      } else {
        const blob = new Blob([result.blob], {
          type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
        });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `audit-logs-${new Date().toISOString().slice(0, 19).replace(/:/g, '-')}.xlsx`;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        URL.revokeObjectURL(url);
        message.success('导出成功');
      }
    } catch (e) {
      message.error(e instanceof Error ? e.message : '导出失败');
    } finally {
      setExporting(false);
    }
  };

  const auditColumns: ProColumns<API.AuditLogDto>[] = [
    {
      sorter: { multiple: 98 },
      title: '方法',
      dataIndex: 'httpMethod',
      width: 92,
      valueEnum: methods.valueEnum,
      search: methods.items.length > 0,
    },
    {
      sorter: { multiple: 97 },
      title: '请求路径',
      dataIndex: 'url',
      width: 230,
      ellipsis: true,
      render: (_, r) => {
        const path = r.url?.split(/[?#]/)[0]?.replace(/^https?:\/\/[^/]+/i, '');
        return (
          <span title={r.url}>
            {path && path.length > 31 ? `…${path.slice(-30)}` : path || '—'}
          </span>
        );
      },
    },
    {
      sorter: { multiple: 96 },
      title: 'HTTP 状态',
      dataIndex: 'httpStatusCode',
      width: 115,
      render: (_, row) =>
        row.httpStatusCode ? (
          <Tag color={row.httpStatusCode >= 400 ? 'error' : undefined}>
            {row.httpStatusCode}
          </Tag>
        ) : (
          '—'
        ),
    },
    {
      sorter: { multiple: 91 },
      title: '耗时(ms)',
      dataIndex: 'executionDuration',
      width: 103,
    },
    {
      sorter: { multiple: 94 },
      title: '处理状态',
      dataIndex: 'isHandled',
      width: 110,
      render: renderHandleState,
    },
    {
      sorter: { multiple: 100 },
      title: '时间',
      dataIndex: 'executionTime',
      valueType: 'dateTime',
      width: 185,
      render: (_, row) => formatForDisplay(row.executionTime),
    },
    {
      sorter: { multiple: 99 },
      title: '用户',
      dataIndex: 'userName',
      width: 135,
      ellipsis: true,
    },
    {
      sorter: { multiple: 95 },
      title: '关联 ID',
      dataIndex: 'correlationId',
      width: 460,
      render: (_, record) => (
        <CorrelationIdText
          value={record.correlationId}
          linkTo={operationsLink}
          linkText="查关联操作日志"
        />
      ),
    },
    { title: '未处理错误', dataIndex: 'unhandledError', hideInTable: true },
    { title: '有异常', dataIndex: 'hasException', hideInTable: true },
    {
      width: 72,
      fixed: 'right',
      title: '操作',
      valueType: 'option',
      render: (_, record) => (
        <Button
          type="link"
          size="small"
          disabled={!record.id}
          onClick={() => record.id && setDetailId(record.id)}
        >
          详情
        </Button>
      ),
    },
  ];
  const auditGrid = useProQuery(queryAuditLogs, {
    onQueryChange: setExportQuery,
    name: '接口审计日志',
    scope: initialCorrelationId,
    remember: true,
    detailId,
    restoreDetail: (id, rows) => {
      if (rows.some((item) => item.id === id)) setDetailId(id);
    },
    columns: auditColumns,
    kinds: {
      executionDuration: 'number',
      httpStatusCode: 'number',
      isHandled: 'boolean',
      hasException: 'boolean',
      unhandledError: 'boolean',
    },
    initialFilters: initialCorrelationId
      ? [
          {
            field: 'correlationId',
            join: 'and',
            conditions: [{ op: 'eq', value: initialCorrelationId }],
          },
        ]
      : [],
  });
  const actionColumns: TableColumnsType<API.AuditLogActionDto> = [
    {
      sorter: localSorter('serviceName'),
      title: '服务',
      dataIndex: 'serviceName',
      ellipsis: true,
    },
    {
      sorter: localSorter('methodName'),
      title: '方法',
      dataIndex: 'methodName',
    },
    {
      sorter: localSorter('executionDuration', 'number'),
      title: '耗时(ms)',
      dataIndex: 'executionDuration',
      width: 120,
    },
  ];
  const actionGrid = useLocalRows(detail?.actions, {
    name: '调用',
    keywordFields: ['serviceName', 'methodName'],
    recordId: detail?.id,
  });
  const changesColumns: TableColumnsType<API.EntityChangeDto> = [
    {
      sorter: localSorter('entityTypeFullName'),
      title: '实体',
      dataIndex: 'entityTypeFullName',
      ellipsis: true,
    },
    {
      sorter: localSorter('entityId'),
      title: '实体 Id',
      dataIndex: 'entityId',
    },
    {
      sorter: localSorter('changeType', 'number'),
      title: '类型',
      dataIndex: 'changeType',
      render: (_, record) => changeTypeText(record.changeType),
    },
    {
      title: '操作',
      width: 164,
      render: (_, record) => (
        <Space size={12}>
          <Button
            type="link"
            size="small"
            style={{ paddingInline: 0 }}
            onClick={() => setPropertyTarget(record.propertyChanges)}
          >
            属性变更
          </Button>
          <Button
            type="link"
            size="small"
            style={{ paddingInline: 0 }}
            onClick={() =>
              setHistoryDrawer({
                open: true,
                entityTypeFullName: record.entityTypeFullName,
                entityId: record.entityId,
              })
            }
          >
            完整历史
          </Button>
        </Space>
      ),
    },
  ];
  const changesGrid = useLocalRows(detail?.entityChanges, {
    name: '实体变更',
    keywordFields: ['entityTypeFullName', 'entityId'],
    recordId: detail?.id,
  });

  return (
    <PageContainer title="接口审计日志" extra={configurationEntry}>
      <div className="admin-table-toolbar">
        {auditGrid.searchBox}
        {access.canExportAuditLogs && (
          <Button
            type="primary"
            icon={<DownloadOutlined />}
            disabled={!exportQuery}
            loading={exporting}
            onClick={handleExport}
          >
            导出 Excel
          </Button>
        )}
      </div>
      <ProTable<API.AuditLogDto>
        {...listDefaults}
        aria-label="接口审计日志"
        rowKey="id"
        columns={auditColumns}
        pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
        {...auditGrid.queryProps}
        scroll={{ x: 1502 }}
      />

      <Drawer
        title="审计详情"
        extra={
          access.canHandleAuditLogErrors &&
          detail &&
          !detailQuery.isError &&
          (detail.isHandled ? (
            <Button onClick={() => handleUnmarkHandled(detail)}>
              取消处理
            </Button>
          ) : (
            isAuditLogError(detail) && (
              <Button
                onClick={() => {
                  setHandleNote('');
                  setHandleTarget(detail);
                }}
              >
                标记已处理
              </Button>
            )
          ))
        }
        open={!!detailId}
        loading={detailQuery.isLoading}
        onClose={() => setDetailId('')}
        size={880}
        destroyOnHidden
      >
        {detailQuery.isError ? (
          <Alert
            type="error"
            title="审计详情加载失败"
            action={
              <Button onClick={() => void detailQuery.refetch()}>重试</Button>
            }
          />
        ) : (
          detail && (
            <>
              <ProDescriptions
                column={1}
                bordered
                dataSource={detail}
                columns={[
                  { title: '用户', dataIndex: 'userName' },
                  { title: '方法', dataIndex: 'httpMethod' },
                  { title: 'URL', dataIndex: 'url' },
                  { title: 'HTTP 状态', dataIndex: 'httpStatusCode' },
                  { title: '耗时(ms)', dataIndex: 'executionDuration' },
                  {
                    title: '时间',
                    dataIndex: 'executionTime',
                    render: (_, row) => formatForDisplay(row?.executionTime),
                  },
                  { title: '客户端', dataIndex: 'clientId' },
                  {
                    title: 'IP',
                    dataIndex: 'clientIpAddress',
                    render: (_, record) =>
                      `${record?.clientIpAddress ?? '-'}${
                        record?.ipLocation ? `（${record.ipLocation}）` : ''
                      }`,
                  },
                  {
                    title: '关联 ID',
                    dataIndex: 'correlationId',
                    render: (_, record) => (
                      <CorrelationIdText
                        value={record?.correlationId}
                        linkTo={operationsLink}
                        linkText="查关联操作日志"
                      />
                    ),
                  },
                  {
                    title: '处理状态',
                    dataIndex: 'isHandled',
                    hideInDescriptions:
                      !detail?.isHandled && !isAuditLogError(detail),
                    render: (_, record) =>
                      !record?.isHandled
                        ? '未处理'
                        : `已处理 · ${record?.handledBy ?? '-'} · ${formatForDisplay(record?.handledAt)}${
                            record?.handleNote
                              ? ` · 备注：${record.handleNote}`
                              : ''
                          }`,
                  },
                  {
                    title: '异常',
                    dataIndex: 'exceptions',
                    valueType: 'jsonCode',
                  },
                ]}
              />

              <strong>{'调用'}</strong>
              <div className="admin-table-toolbar">{actionGrid.searchBox}</div>
              <Table
                size="middle"
                scroll={{ x: 'max-content' }}
                aria-label="调用"
                columns={actionColumns}
                dataSource={actionGrid.dataSource}
                pagination={listDefaults.pagination}
              />

              <strong>{'实体变更'}</strong>
              <div className="admin-table-toolbar">{changesGrid.searchBox}</div>
              <Table
                size="middle"
                scroll={{ x: 'max-content' }}
                aria-label="实体变更"
                columns={changesColumns}
                dataSource={changesGrid.dataSource}
                pagination={listDefaults.pagination}
              />
            </>
          )
        )}
      </Drawer>
      <Drawer
        open={!!propertyTarget}
        onClose={() => setPropertyTarget(undefined)}
        title="属性变更"
        size={720}
        destroyOnHidden
      >
        <PropertyChangesTable propertyChanges={propertyTarget} />
      </Drawer>
      <Modal
        title="标记为已处理"
        open={!!handleTarget && access.canHandleAuditLogErrors}
        confirmLoading={handling}
        onCancel={() => setHandleTarget(undefined)}
        onOk={confirmMarkHandled}
        destroyOnHidden
      >
        <p>
          将「{handleTarget?.httpMethod} {handleTarget?.url}」标记为已处理，
          记录处理人与时间；可填写处置备注（结论/根因/工单号）。
        </p>
        <Input.TextArea
          value={handleNote}
          onChange={(e) => setHandleNote(e.target.value)}
          placeholder="处置备注（可选）"
          rows={3}
          maxLength={500}
          showCount
        />
      </Modal>
      <EntityChangeHistoryDrawer
        key={historyDrawer.entityId ?? 'none'}
        open={historyDrawer.open}
        onClose={() => setHistoryDrawer({ open: false })}
        entityTypeFullName={historyDrawer.entityTypeFullName}
        entityId={historyDrawer.entityId}
      />
    </PageContainer>
  );
};

export default function Page() {
  const [params] = useSearchParams();
  const correlationId = params.get('correlationId') || undefined;
  return (
    <FrameworkConfiguration owner="audit">
      {(configurationEntry) => (
        <AuditLogsPage
          key={correlationId}
          initialCorrelationId={correlationId}
          configurationEntry={configurationEntry}
        />
      )}
    </FrameworkConfiguration>
  );
}

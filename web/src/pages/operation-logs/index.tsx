import {
  PageContainer,
  type ProColumns,
  ProDescriptions,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess, useSearchParams } from '@umijs/max';
import { Button, Drawer, Space, Tag, Typography } from 'antd';
import { useMemo, useState } from 'react';
import { type OperationLogDto, queryOperationLogs } from '@/abp/operationLogs';
import CorrelationIdText from '@/components/CorrelationIdText';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import UserNameWithId from '@/components/UserNameWithId';
import { useMenuPaths } from '@/hooks/useMenuPaths';
import { formatForDisplay } from '@/utils/time';

const formatExtra = (extra?: string | null) => {
  if (!extra) {
    return undefined;
  }
  try {
    return JSON.stringify(JSON.parse(extra), null, 2);
  } catch {
    return extra;
  }
};

function OperationLogsPage({ correlationId }: { correlationId?: string }) {
  const access = useAccess();
  const menuPaths = useMenuPaths();
  const auditLink =
    access.canManageAuditLogs && menuPaths.has('/administration/audit-logs')
      ? '/administration/audit-logs'
      : undefined;
  const [detail, setDetail] = useState<OperationLogDto>();
  const columns = useMemo<ProColumns<OperationLogDto>[]>(
    () => [
      {
        dataIndex: 'executionTime',
        sorter: true,
        title: '时间',
        width: 190,
        defaultSortOrder: 'descend',
        render: (_, row) => formatForDisplay(row.executionTime),
      },
      {
        dataIndex: 'success',
        sorter: { multiple: 92 },
        title: '业务结果',
        valueEnum: { true: '成功', false: '失败' },
        width: 110,
        render: (_, data) =>
          data && (
            <Tag color={data.success ? 'success' : 'error'}>
              {data.success ? '成功' : '失败'}
            </Tag>
          ),
      },
      {
        dataIndex: 'userName',
        sorter: { multiple: 98 },
        title: '用户',
        width: 160,
        render: (_, row) => (
          <UserNameWithId id={row.userId} name={row.userName} />
        ),
      },
      {
        dataIndex: 'type',
        sorter: { multiple: 97 },
        title: '模块',
        width: 140,
        ellipsis: true,
      },
      {
        dataIndex: 'subType',
        sorter: { multiple: 96 },
        title: '操作名',
        width: 150,
        ellipsis: true,
      },
      {
        dataIndex: 'bizId',
        sorter: { multiple: 95 },
        title: '业务编号',
        width: 195,
        ellipsis: true,
        render: (_, { bizId: value }) =>
          value && (
            <Typography.Text
              style={{ maxWidth: 175 }}
              ellipsis={{ tooltip: value }}
              copyable={{ text: value }}
            >
              {value}
            </Typography.Text>
          ),
      },
      {
        dataIndex: 'action',
        sorter: { multiple: 94 },
        title: '明细',
        width: 250,
        ellipsis: true,
      },
      {
        dataIndex: 'correlationId',
        sorter: { multiple: 93 },
        title: '关联 ID',
        width: access.canManageAuditLogs ? 440 : 320,
        render: (_, { correlationId: value }) => (
          <CorrelationIdText
            value={value}
            linkTo={auditLink}
            linkText="查关联审计日志"
          />
        ),
      },
      {
        dataIndex: 'duration',
        sorter: { multiple: 91 },
        title: '耗时（ms）',
        width: 140,
      },
      {
        key: 'details',
        fixed: 'right',
        valueType: 'option',
        title: '操作',
        width: 100,
        render: (_, data) =>
          data && (
            <Button type="link" size="small" onClick={() => setDetail(data)}>
              详情
            </Button>
          ),
      },
    ],
    [auditLink],
  );
  const list = useProQuery(queryOperationLogs, {
    name: '操作日志',
    scope: correlationId,
    remember: true,
    detailId: detail?.id,
    restoreDetail: (id, rows) => setDetail(rows.find((item) => item.id === id)),
    columns,
    initialFilters: correlationId
      ? [
          {
            field: 'correlationId',
            join: 'and',
            conditions: [{ op: 'eq', value: correlationId }],
          },
        ]
      : [],
    kinds: {
      executionTime: 'date',
      success: 'boolean',
      duration: 'number',
      correlationId: 'identifier',
    },
    search: { label: '跨列搜索操作日志', enterButton: '搜索' },
  });

  return (
    <PageContainer>
      <Space orientation="vertical" style={{ width: '100%' }}>
        {list.searchBox}
        <ProTable<OperationLogDto>
          {...listDefaults}
          aria-label="操作日志"
          scroll={{ x: 1900 }}
          columns={columns}
          {...list.queryProps}
          rowKey="id"
        />
      </Space>
      <Drawer
        title={detail ? `${detail.type} · ${detail.subType}` : ''}
        open={!!detail}
        onClose={() => setDetail(undefined)}
        size={720}
        destroyOnHidden
      >
        <ProDescriptions<OperationLogDto>
          column={1}
          bordered
          dataSource={detail}
          columns={[
            {
              title: '业务结果',
              dataIndex: 'success',
              render: (_, row) => (
                <Tag color={row?.success ? 'success' : 'error'}>
                  {row?.success ? '成功' : '失败'}
                </Tag>
              ),
            },
            {
              title: '失败原因',
              dataIndex: 'errorMessage',
              hideInDescriptions: detail?.success !== false,
              render: (_, row) =>
                row?.errorMessage || '未记录具体原因，请核对关联审计日志。',
            },
            {
              title: '时间',
              dataIndex: 'executionTime',
              render: (_, row) => formatForDisplay(row?.executionTime),
            },
            {
              title: '用户',
              dataIndex: 'userName',
              render: (_, row) => (
                <UserNameWithId id={row.userId} name={row.userName} />
              ),
            },
            { title: '模块', dataIndex: 'type' },
            { title: '操作名', dataIndex: 'subType' },
            { title: '业务编号', dataIndex: 'bizId' },
            {
              title: '明细',
              dataIndex: 'action',
              render: (_, record) => (
                <Typography.Paragraph style={{ whiteSpace: 'pre-wrap' }}>
                  {record?.action}
                </Typography.Paragraph>
              ),
            },
            {
              title: '附加数据',
              hideInDescriptions: !detail?.extra,
              dataIndex: 'extra',
              render: (_, record) => {
                const text = formatExtra(record?.extra);
                return text ? (
                  <details>
                    <summary style={{ cursor: 'pointer' }}>
                      查看附加数据
                    </summary>
                    <pre
                      style={{
                        whiteSpace: 'pre-wrap',
                        overflowWrap: 'anywhere',
                      }}
                    >
                      {text}
                    </pre>
                  </details>
                ) : (
                  '-'
                );
              },
            },
            {
              title: '请求',
              dataIndex: 'requestMethod',
              render: (_, record) =>
                record
                  ? `${record.requestMethod ?? ''} ${record.requestUrl ?? ''}`
                  : '',
            },
            {
              title: 'IP',
              dataIndex: 'clientIpAddress',
              render: (_, record) =>
                record
                  ? `${record.clientIpAddress ?? '-'}${record.ipLocation ? `（${record.ipLocation}）` : ''}`
                  : '',
            },
            { title: 'User-Agent', dataIndex: 'userAgent' },
            {
              title: '关联 ID',
              dataIndex: 'correlationId',
              render: (_, record) => (
                <CorrelationIdText
                  value={record?.correlationId}
                  linkTo={auditLink}
                  linkText="查关联审计日志"
                />
              ),
            },
            {
              title: '耗时',
              dataIndex: 'duration',
              render: (_, record) => `${record?.duration ?? 0} ms`,
            },
          ]}
        />
      </Drawer>
    </PageContainer>
  );
}

export default function Page() {
  const [params] = useSearchParams();
  const correlationId = params.get('correlationId') || undefined;
  return (
    <OperationLogsPage key={correlationId} correlationId={correlationId} />
  );
}

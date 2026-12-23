import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { Access, useAccess } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  DatePicker,
  Descriptions,
  Drawer,
  Space,
  Switch,
  Table,
  Tag,
  Typography,
} from 'antd';
import dayjs from 'dayjs';
import type React from 'react';
import { useState } from 'react';
import { gridScope } from '@/abp/businessGrid';
import {
  type FinReconcileRunDto,
  financeErrorText,
  financeGridQueries,
  type ProjectionDiff,
  runReconcile,
} from '@/abp/finance';
import { financeHelpHeader } from '@/components/FinanceHelp';
import { FinanceStateView, useFinanceLoad } from '@/components/FinanceState';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

import { formatForDisplay, rangeToUtcBounds } from '@/utils/time';

const { RangePicker } = DatePicker;

const ReconcilePage: React.FC = () => {
  const { message } = App.useApp();
  const access = useAccess();
  const load = useFinanceLoad();
  const [range, setRange] = useState<[dayjs.Dayjs, dayjs.Dayjs]>([
    dayjs().startOf('month'),
    dayjs(),
  ]);
  const [includeDemo, setIncludeDemo] = useState(false);
  const emptyText = access.canRunFinanceReconcile
    ? '暂无对账批次，选择日期范围后开始对账'
    : '暂无对账批次';
  const [detail, setDetail] = useState<FinReconcileRunDto>();
  const [running, setRunning] = useState(false);

  const reconcilesGridScope = gridScope({ includeDemo });
  const reconcilesColumns: ProColumns<FinReconcileRunDto>[] = [
    {
      sorter: { multiple: 97 },
      title: '差异项数',
      dataIndex: 'diffCount',
      width: 135,
      render: (_, r) =>
        r.diffCount > 0 ? (
          <Button type="link" size="small" danger onClick={() => setDetail(r)}>
            {r.diffCount} 项差异
          </Button>
        ) : (
          <Tag color="success">无差异</Tag>
        ),
    },
    {
      sorter: { multiple: 100 },
      title: '对账类型',
      dataIndex: 'type',
      width: 140,
      render: (_, r) =>
        r.type === 'ledger-internal' ? '账簿内部核对' : r.type,
    },
    {
      sorter: { multiple: 99 },
      title: '过账起始',
      dataIndex: 'rangeStart',
      width: 200,
      render: (_, r) => formatForDisplay(r.rangeStart),
    },
    {
      sorter: { multiple: 98 },
      title: '过账截止',
      dataIndex: 'rangeEnd',
      width: 200,
      render: (_, r) => formatForDisplay(r.rangeEnd),
    },
    {
      sorter: { multiple: 96 },
      title: '演示单据',
      dataIndex: 'excludedDemo',
      width: 100,
      render: (_, r) => (r.excludedDemo ? '已排除' : '已包含'),
    },
    { title: '对账结果', dataIndex: 'status', hideInTable: true },
    {
      sorter: { multiple: 94 },
      title: '执行时间',
      dataIndex: 'createdAt',
      render: (_, r) => formatForDisplay(r.createdAt),
      width: 170,
    },
  ];
  const reconcilesGrid = useProQuery<FinReconcileRunDto>(
    financeGridQueries.reconciles,
    {
      name: '对账记录',
      remember: true,
      columns: reconcilesColumns,
      kinds: {
        excludedDemo: 'boolean',
        createdAt: 'date',
        rangeStart: 'date',
        rangeEnd: 'date',
        diffCount: 'number',
      },
      scope: reconcilesGridScope,
    },
  );
  return (
    <PageContainer {...financeHelpHeader('A5', '账务对账')}>
      <FinanceStateView
        state={load.state}
        errorText={load.errorText}
        onRetry={load.retry}
      >
        <div className="admin-table-toolbar">
          {reconcilesGrid.searchBox}
          <Space wrap>
            <Access accessible={!!access.canViewFinanceReconcile}>
              <span>
                包含演示单据{' '}
                <Switch
                  aria-label="包含演示单据"
                  checked={includeDemo}
                  onChange={setIncludeDemo}
                />
              </span>
            </Access>
            <Access accessible={!!access.canRunFinanceReconcile}>
              <Space wrap>
                <span>对账区间（按过账时间）</span>
                <RangePicker
                  style={{ maxWidth: '100%' }}
                  value={range}
                  onChange={(v) => {
                    if (v?.[0] && v?.[1]) setRange([v[0], v[1]]);
                  }}
                />
                <Button
                  type="primary"
                  loading={running}
                  onClick={async () => {
                    setRunning(true);
                    try {
                      const b = rangeToUtcBounds(range[0], range[1]);
                      const row = await runReconcile({
                        rangeStart: b.startUtc,
                        rangeEnd: b.endUtc,
                        includeDemo,
                      });
                      message.success(
                        row.diffCount === 0
                          ? '对账完成：0 差异'
                          : `对账完成：${row.diffCount} 笔差异`,
                      );
                      if (row.diffCount > 0) setDetail(row);
                      reconcilesGrid.refresh();
                    } catch (e) {
                      message.error(financeErrorText(e));
                    } finally {
                      setRunning(false);
                    }
                  }}
                >
                  开始对账
                </Button>
              </Space>
            </Access>
          </Space>
        </div>
        <ProTable<FinReconcileRunDto>
          {...listDefaults}
          aria-label="对账记录"
          rowKey="id"
          locale={{ emptyText }}
          columns={reconcilesColumns}
          {...reconcilesGrid.queryProps}
          key={load.nonce}
        />
        <Drawer
          title="对账差异"
          size={760}
          open={!!detail}
          onClose={() => setDetail(undefined)}
        >
          {detail && (
            <Space
              orientation="vertical"
              size="middle"
              style={{ width: '100%' }}
            >
              <Descriptions
                size="small"
                column={1}
                items={[
                  {
                    key: 'id',
                    label: '对账批次',
                    children: (
                      <Typography.Text copyable>{detail.id}</Typography.Text>
                    ),
                  },
                  {
                    key: 'date',
                    label: '过账区间',
                    children: `${formatForDisplay(detail.rangeStart)} 至 ${formatForDisplay(detail.rangeEnd)}（不含截止时间）`,
                  },
                  {
                    key: 'demo',
                    label: '演示单据',
                    children: detail.excludedDemo ? '已排除' : '已包含',
                  },
                  {
                    key: 'debit',
                    label: '借方合计',
                    children: detail.debit ?? '未提供',
                  },
                  {
                    key: 'credit',
                    label: '贷方合计',
                    children: detail.credit ?? '未提供',
                  },
                ]}
              />
              {detail.unbalanced && (
                <Alert type="error" showIcon title="借贷合计不平" />
              )}
              {!!detail.projectionDiffs?.length && (
                <Table<ProjectionDiff>
                  title={() =>
                    `子账户差异（${detail.projectionDiffs?.length}）`
                  }
                  rowKey="subAccountId"
                  size="small"
                  scroll={{ x: 680 }}
                  dataSource={detail.projectionDiffs}
                  pagination={{ hideOnSinglePage: true }}
                  columns={[
                    {
                      title: '子账户 ID',
                      dataIndex: 'subAccountId',
                      width: 190,
                      render: (id: string) => (
                        <Typography.Text
                          copyable
                          style={{ overflowWrap: 'anywhere' }}
                        >
                          {id}
                        </Typography.Text>
                      ),
                    },
                    {
                      title: '按分录预期',
                      dataIndex: 'expected',
                      align: 'right',
                    },
                    { title: '实际余额', dataIndex: 'actual', align: 'right' },
                    {
                      title: '差额（实际 − 预期）',
                      dataIndex: 'diff',
                      align: 'right',
                    },
                  ]}
                />
              )}
              {detail.diffCount >
                (detail.projectionDiffs?.length ?? 0) +
                  Number(!!detail.unbalanced) && (
                <Alert
                  type="warning"
                  showIcon
                  title="该批次未提供完整差异明细，请按批次 ID 核查。"
                />
              )}
            </Space>
          )}
        </Drawer>
      </FinanceStateView>
    </PageContainer>
  );
};

export default ReconcilePage;

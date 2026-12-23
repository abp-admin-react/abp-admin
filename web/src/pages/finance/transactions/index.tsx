import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess, useLocation } from '@umijs/max';
import {
  App,
  Button,
  DatePicker,
  Descriptions,
  Drawer,
  Form,
  Grid,
  Input,
  Space,
  Table,
  type TableColumnsType,
  Tag,
} from 'antd';
import { useCallback, useEffect, useRef, useState } from 'react';
import { gridScope } from '@/abp/businessGrid';
import {
  type FinVoucherDto,
  financeErrorText,
  financeGridQueries,
  getVoucher,
} from '@/abp/finance';
import { FinanceStateView, useFinanceLoad } from '@/components/FinanceState';
import { localSorter } from '@/components/table/localValues';
import { useLocalRows } from '@/components/table/useLocalRows';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import UserNameWithId, { userIdColumn } from '@/components/UserNameWithId';

import { isNotFound } from '@/requestErrorConfig';
import { formatForDisplay } from '@/utils/time';
import {
  balanceAdjustmentUrl,
  voucherBusinessTypes,
  voucherDetailsUrl,
  voucherSourceUrl,
} from '../vouchers/navigation';

export default function TransactionsPage() {
  const { message } = App.useApp();
  const access = useAccess();
  const location = useLocation();
  const [detail, setDetail] = useState<FinVoucherDto>();
  const detailRequest = useRef(0);
  const load = useFinanceLoad();
  const linkedVoucher = new URLSearchParams(location.search).get('voucherId');

  const openDetail = useCallback(
    async (id: string) => {
      const request = ++detailRequest.current;
      try {
        const result = await getVoucher(id);
        if (request === detailRequest.current) setDetail(result);
      } catch (error) {
        if (request === detailRequest.current) {
          message.error(
            isNotFound(error)
              ? '找不到该笔凭证的分录'
              : financeErrorText(error),
          );
        }
      }
    },
    [message],
  );

  useEffect(() => {
    setDetail(undefined);
    if (linkedVoucher) void openDetail(linkedVoucher);
    return () => {
      detailRequest.current++;
    };
  }, [linkedVoucher, openDetail]);

  const columns: ProColumns<FinVoucherDto>[] = [
    {
      sorter: { multiple: 100 },
      title: '凭证号',
      dataIndex: 'voucherNo',
      width: 150,
      ellipsis: true,
    },
    userIdColumn(99),
    {
      sorter: { multiple: 98 },
      title: '业务类型',
      dataIndex: 'bizType',
      width: 130,
      valueEnum: voucherBusinessTypes,
    },
    {
      sorter: { multiple: 97 },
      title: '业务单号',
      dataIndex: 'bizRefId',
      width: 190,
      ellipsis: true,
    },
    {
      sorter: { multiple: 96 },
      title: '业务阶段',
      dataIndex: 'phase',
      width: 100,
    },
    {
      sorter: { multiple: 95 },
      title: '摘要',
      dataIndex: 'summary',
      width: 230,
      ellipsis: true,
    },
    {
      sorter: { multiple: 94 },
      title: '金额',
      dataIndex: 'amountText',
      width: 150,
      render: (_, row) =>
        `${row.amountText ?? row.debitTotal} ${row.currency ?? ''}`,
    },
    {
      sorter: { multiple: 93 },
      title: '分录数',
      dataIndex: 'entryCount',
      width: 85,
    },
    {
      sorter: { multiple: 92 },
      title: '平衡',
      dataIndex: 'balanced',
      width: 85,
      render: (_, row) =>
        row.debitTotalText === row.creditTotalText ? (
          <Tag color="success">平衡</Tag>
        ) : (
          <Tag color="error">不平衡</Tag>
        ),
    },
    {
      sorter: { multiple: 91 },
      title: '时间',
      dataIndex: 'creationTime',
      width: 180,
      render: (_, row) => formatForDisplay(row.creationTime),
    },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      width: 110,
      render: (_, row) => (
        <Button type="link" size="small" onClick={() => openDetail(row.id)}>
          查看分录
        </Button>
      ),
    },
  ];

  const ownerLabels: Record<string, string> = {
    Platform: '平台',
    User: '用户',
    Agent: '代理',
    Channel: '渠道',
  };
  const entryColumns: TableColumnsType<
    NonNullable<FinVoucherDto['entries']>[number]
  > = [
    {
      sorter: localSorter('accountCode'),
      title: '科目',
      dataIndex: 'accountCode',
      width: 90,
    },
    {
      sorter: localSorter('accountName'),
      title: '名称',
      dataIndex: 'accountName',
      width: 140,
    },
    {
      sorter: localSorter('ownerType'),
      title: '归属类型',
      dataIndex: 'ownerType',
      width: 90,
      render: (value: string) => ownerLabels[value] ?? value,
    },
    {
      sorter: localSorter('ownerId'),
      title: '归属',
      dataIndex: 'ownerId',
      width: 190,
      render: (_, row) =>
        row.ownerType === 'User' ? (
          <UserNameWithId id={row.ownerId} name={row.userDisplayName} />
        ) : (
          row.ownerId || '—'
        ),
    },
    {
      sorter: localSorter('bucket'),
      title: '余额桶',
      dataIndex: 'bucket',
      width: 100,
      render: (value: string) => value || '—',
    },
    {
      sorter: localSorter('changeAmountText', 'decimal'),
      title: '变动金额',
      dataIndex: 'changeAmountText',
      width: 160,
      render: (value: string) => (
        <span style={{ whiteSpace: 'nowrap' }}>{value}</span>
      ),
    },
    {
      sorter: localSorter('balanceAfterText', 'decimal'),
      title: '变动后余额',
      dataIndex: 'balanceAfterText',
      width: 240,
      render: (value: string | null) => (
        <span style={{ whiteSpace: 'nowrap' }}>{value ?? '—'}</span>
      ),
    },
  ];
  const voucherEntries = useLocalRows<
    NonNullable<FinVoucherDto['entries']>[number]
  >(detail?.entries ?? [], {
    name: '资金流水分录',
    keywordFields: [
      'accountCode',
      'accountName',
      'ownerId',
      'userDisplayName',
      'bucket',
    ],
    recordId: detail?.id,
  });
  const small = Grid.useBreakpoint().xs;
  const [rangeOpen, setRangeOpen] = useState(false);
  const [rangeForm] = Form.useForm();
  const [scope, setScope] = useState<{
    voucherId?: string;
    email?: string;
    startTime?: string;
    endTime?: string;
  }>({});
  const vouchersGridScope = gridScope({
    ...scope,
    voucherId: linkedVoucher || scope.voucherId,
  });
  const vouchersGrid = useProQuery<FinVoucherDto>(financeGridQueries.vouchers, {
    name: '会计凭证',
    remember: true,
    columns,
    kinds: {
      balanced: 'boolean',
      amountText: 'decimal',
      entryCount: 'number',
      creationTime: 'date',
    },
    scope: vouchersGridScope,
  });
  return (
    <PageContainer
      title={false}
      extra={
        access.canViewFinanceVouchers && (
          <Link to="/finance/vouchers">返回会计凭证</Link>
        )
      }
    >
      <FinanceStateView
        state={load.state}
        errorText={load.errorText}
        onRetry={load.retry}
      >
        <div className="admin-table-toolbar">
          {vouchersGrid.searchBox}
          <Space wrap>
            <Button
              aria-expanded={rangeOpen}
              onClick={() => setRangeOpen((v) => !v)}
            >
              {rangeOpen ? '收起查询范围' : '查询范围'}
              {(scope.email || scope.voucherId || scope.startTime) &&
                '（已限定）'}
            </Button>
            {(scope.email || scope.voucherId || scope.startTime) && (
              <Button
                onClick={() => {
                  rangeForm.resetFields();
                  setScope({});
                  setRangeOpen(false);
                }}
              >
                清除范围
              </Button>
            )}
          </Space>
        </div>
        <Form
          form={rangeForm}
          layout={small ? 'vertical' : 'inline'}
          style={{
            display: rangeOpen ? (small ? 'block' : 'flex') : 'none',
            gap: 12,
            marginBottom: 12,
          }}
          onFinish={(values: {
            voucherId?: string;
            email?: string;
            dateRange?: [import('dayjs').Dayjs, import('dayjs').Dayjs];
          }) => {
            setScope({
              voucherId: values.voucherId?.trim(),
              email: values.email?.trim(),
              startTime: values.dateRange?.[0].toISOString(),
              endTime: values.dateRange?.[1].toISOString(),
            });
            setRangeOpen(false);
          }}
        >
          {!linkedVoucher && (
            <Form.Item name="voucherId" label="凭证 ID">
              <Input allowClear />
            </Form.Item>
          )}
          <Form.Item name="email" label="用户邮箱">
            <Input allowClear />
          </Form.Item>
          <Form.Item
            name="dateRange"
            label="时间范围"
            style={{ minWidth: 0, maxWidth: '100%' }}
          >
            <DatePicker.RangePicker showTime style={{ maxWidth: '100%' }} />
          </Form.Item>
          <Button type="primary" htmlType="submit">
            应用范围
          </Button>
        </Form>
        <ProTable<FinVoucherDto>
          {...listDefaults}
          aria-label="会计凭证"
          rowKey="id"
          columns={columns}
          {...vouchersGrid.queryProps}
          key={`${load.nonce}:${linkedVoucher ?? ''}`}
        />
      </FinanceStateView>
      <Drawer
        title={
          detail?.voucherNo ? `分录明细 · ${detail.voucherNo}` : '分录明细'
        }
        size={1150}
        open={!!detail}
        onClose={() => {
          detailRequest.current++;
          setDetail(undefined);
        }}
      >
        {detail && (
          <>
            <Descriptions
              column={2}
              size="small"
              items={[
                {
                  key: 'id',
                  label: '凭证 ID',
                  children: (
                    <Link to={voucherDetailsUrl(detail.id)}>{detail.id}</Link>
                  ),
                },
                {
                  key: 'time',
                  label: '时间',
                  children: formatForDisplay(detail.creationTime),
                },
                {
                  key: 'type',
                  label: '业务类型',
                  children:
                    voucherBusinessTypes[detail.bizType] ?? detail.bizType,
                },
                { key: 'phase', label: '业务阶段', children: detail.phase },
                {
                  key: 'ref',
                  label: '业务单号',
                  children:
                    detail.bizType === 'wallet-adjust' &&
                    access.canViewBalanceAdjustments ? (
                      <Link to={balanceAdjustmentUrl(detail.bizRefId)}>
                        {detail.bizRefId}
                      </Link>
                    ) : access.canViewFinanceBizDocs ? (
                      <Link to={voucherSourceUrl(detail.bizRefId)}>
                        {detail.bizRefId}
                      </Link>
                    ) : (
                      detail.bizRefId
                    ),
                },
                {
                  key: 'user',
                  label: '用户',
                  children: (
                    <UserNameWithId
                      id={detail.userId}
                      name={detail.userDisplayName}
                    />
                  ),
                },
                {
                  key: 'summary',
                  label: '摘要',
                  children: detail.summary ?? '—',
                  span: 2,
                },
              ]}
            />
            <div className="admin-table-toolbar">
              {voucherEntries.searchBox}
            </div>
            <Table<NonNullable<FinVoucherDto['entries']>[number]>
              size="middle"
              scroll={{ x: 'max-content' }}
              aria-label="资金流水分录"
              rowKey={(data) => String(data.seq)}
              columns={entryColumns}
              dataSource={voucherEntries.dataSource}
              pagination={listDefaults.pagination}
            />
          </>
        )}
      </Drawer>
    </PageContainer>
  );
}

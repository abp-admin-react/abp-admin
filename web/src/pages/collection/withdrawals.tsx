import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess, useLocation } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  Card,
  Descriptions,
  Drawer,
  Empty,
  Input,
  Modal,
  Select,
  Space,
  Spin,
  Table,
  Tag,
  Typography,
} from 'antd';
import { useCallback, useEffect, useRef, useState } from 'react';
import { businessGridQueries, gridScope } from '@/abp/businessGrid';
import { financeErrorText } from '@/abp/finance';
import { currencyLabel } from '@/abp/ordering';
import {
  approveWithdraw,
  completeWithdraw,
  getHotWallet,
  getWithdrawals,
  getWithdrawStatus,
  refundWithdraw,
  rejectWithdraw,
  retryWithdraw,
  WD_STATUS_LABELS,
  type WithdrawHotWalletStatusDto,
  type WithdrawOrderDto,
  type WithdrawStatusDto,
} from '@/abp/withdrawal';
import {
  ConfigurationLink,
  ConfigurationPage,
  useConfigurationLocation,
} from '@/components/ContextConfiguration';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import UserNameWithId, { userIdColumn } from '@/components/UserNameWithId';

import { useModuleEnabled } from '@/hooks/useModuleAvailability';
import { withdrawalVouchersUrl } from '@/pages/finance/vouchers/navigation';
import { queryClient } from '@/queryClient';
import { uuidPattern } from '@/utils/uuid';
import { RecordFocus } from './record-focus';
import {
  memberFundsUrl,
  withdrawalFundsUrl,
  withdrawalRecordUrl,
} from './record-links';
import { Web3RuleSection } from './rules';

const { Text } = Typography;

function units(amount: string) {
  const [whole, decimal = ''] = amount.split('.');
  return BigInt(whole + decimal.padEnd(18, '0'));
}

function batchTotals(
  rows: WithdrawOrderDto[],
  field: 'actualAmount' | 'amount',
) {
  const sums = new Map<string, bigint>();
  for (const row of rows) {
    const currency = currencyLabel(row.currency);
    sums.set(currency, (sums.get(currency) ?? BigInt(0)) + units(row[field]));
  }
  return Array.from(sums, ([currency, sum]) => {
    const value = sum.toString().padStart(19, '0');
    const decimal = value.slice(-18).replace(/0+$/, '');
    return `${value.slice(0, -18) + (decimal ? `.${decimal}` : '')} ${currency}`;
  }).join('、');
}

function WithdrawalFacts({ row }: { row: WithdrawOrderDto }) {
  return (
    <Descriptions
      column={1}
      size="small"
      items={[
        {
          key: 'user',
          label: '用户',
          children: (
            <div>
              {row.userDisplayName && (
                <strong>
                  {row.userDisplayName}
                  <br />
                </strong>
              )}
              <Text copyable>{row.userId}</Text>
            </div>
          ),
        },
        {
          key: 'net',
          label: '净出账',
          children: (
            <strong>
              {row.actualAmount} {currencyLabel(row.currency)}
            </strong>
          ),
        },
        {
          key: 'gross',
          label: '申请总额',
          children: `${row.amount} ${currencyLabel(row.currency)}（含手续费 ${row.fee} ${currencyLabel(row.currency)}）`,
        },
        { key: 'network', label: '收款网络', children: row.networkName },
        {
          key: 'address',
          label: '收款地址',
          children: (
            <Text copyable style={{ overflowWrap: 'anywhere' }}>
              {row.toAddress}
            </Text>
          ),
        },
        {
          key: 'id',
          label: '提现单号',
          children: <Text copyable>{row.id}</Text>,
        },
        ...(row.broadcastSenderAddress
          ? [
              {
                key: 'from',
                label: '原打款钱包',
                children: <Text copyable>{row.broadcastSenderAddress}</Text>,
              },
            ]
          : []),
        ...(row.txHash
          ? [
              {
                key: 'hash',
                label: '链上哈希',
                children: <Text copyable>{row.txHash}</Text>,
              },
            ]
          : []),
        ...(row.failReason
          ? [{ key: 'failure', label: '失败原因', children: row.failReason }]
          : []),
        ...(row.auditRemark
          ? [{ key: 'remark', label: '审核意见', children: row.auditRemark }]
          : []),
      ]}
    />
  );
}

export default function WithdrawalsPage() {
  const access = useAccess();
  const { search } = useLocation();
  const { setting, link } = useConfigurationLocation();
  const canView = access.canAdminWithdrawals;
  const canConfigure =
    access.canConfigureCollectionNetwork ||
    (access.canManageCollectionWallets && access.canAdminWithdrawals);
  const acceptingRequests = useModuleEnabled('Chain');
  if (canConfigure && (setting === 'withdraw' || !canView)) {
    return (
      <ConfigurationPage
        parent="提现审核与打款"
        title="提现规则与启停"
        help="设置提现条件，控制是否受理新申请。暂停受理后仍需处理已有申请。"
        returnTo={canView ? link() : undefined}
      >
        <Web3RuleSection section="Withdraw" />
      </ConfigurationPage>
    );
  }
  const query = new URLSearchParams(search);
  const initialStatus = query.get('status') || undefined;
  const withdrawalId = query.get('withdrawalId') || undefined;
  return (
    <PageContainer
      title="提现审核与打款"
      extra={
        canConfigure && (
          <ConfigurationLink to={link('withdraw')}>
            提现规则与启停
          </ConfigurationLink>
        )
      }
    >
      {canView ? (
        <>
          {!acceptingRequests && (
            <Alert
              type="warning"
              showIcon
              title="暂停受理新提现"
              description="可以继续查看已有记录和处理提现尾单。"
              style={{ marginBottom: 12 }}
            />
          )}
          <WithdrawalRecords
            key={`${initialStatus ?? ''}:${withdrawalId ?? ''}`}
            initialStatus={initialStatus}
            withdrawalId={withdrawalId}
          />
        </>
      ) : (
        <Empty description="暂无提现查看权限" />
      )}
    </PageContainer>
  );
}

function WithdrawalRecords({
  initialStatus,
  withdrawalId,
}: {
  initialStatus?: string;
  withdrawalId?: string;
}) {
  const access = useAccess();
  const { message } = App.useApp();
  const [data, setData] = useState<WithdrawOrderDto[]>([]);
  const focused = withdrawalId !== undefined;
  const invalidId = focused && !uuidPattern.test(withdrawalId);
  const [loading, setLoading] = useState(focused && !invalidId);
  const [loadFailed, setLoadFailed] = useState(false);
  const [statusFilter, setStatusFilter] = useState(
    initialStatus === 'all'
      ? ''
      : initialStatus && Object.hasOwn(WD_STATUS_LABELS, initialStatus)
        ? initialStatus
        : 'Pending',
  );
  const [status, setStatus] = useState<WithdrawStatusDto>();
  const [statusError, setStatusError] = useState(false);
  const [hotWallet, setHotWallet] = useState<WithdrawHotWalletStatusDto>();
  const [walletLoading, setWalletLoading] = useState(true);
  const [walletError, setWalletError] = useState(false);
  const latestLoad = useRef(0);
  const record = focused ? data[0] : undefined;
  const followingPayout =
    record?.status === 'Processing' || record?.status === 'Broadcasting';

  const statusRequest = useRef(0);
  const loadStatus = useCallback(async () => {
    const version = ++statusRequest.current;
    const next = await getWithdrawStatus().catch(() => undefined);
    if (version !== statusRequest.current) return;
    setStatus(next);
    setStatusError(!next);
  }, []);

  const reloadCards = useCallback(async () => {
    setStatusError(false);
    setWalletError(false);
    setWalletLoading(true);
    await Promise.all([
      loadStatus(),
      getHotWallet()
        .then(setHotWallet)
        .catch(() => setWalletError(true)),
    ]);
    setWalletLoading(false);
  }, [loadStatus]);

  const [detail, setDetail] = useState<WithdrawOrderDto>();
  const current = focused ? record : detail;
  const [decision, setDecision] = useState<
    'approve' | 'reject' | 'refund' | 'complete' | 'retry'
  >();
  const [remark, setRemark] = useState('');
  const [txHashInput, setTxHashInput] = useState('');
  const [acting, setActing] = useState(false);
  const actionInProgress = useRef(false);
  const [selectedRows, setSelectedRows] = useState<WithdrawOrderDto[]>([]);
  const selectedIds = selectedRows.map((row) => row.id);
  const [batchAction, setBatchAction] = useState<'approve' | 'reject'>();
  const approving = batchAction === 'approve';
  const batchLabel = approving ? '批量通过' : '批量拒绝';

  const submitWithdrawals = async (
    target: string | string[],
    action: (id: string) => Promise<void>,
    label: string,
  ) => {
    const batch = Array.isArray(target);
    const ids = batch ? target : [target];
    if (actionInProgress.current || !ids.length) return;
    actionInProgress.current = true;
    setActing(true);
    try {
      let failed = 0;
      let firstError = '';
      for (const id of ids) {
        try {
          await action(String(id));
        } catch (e) {
          if (!batch) throw e;
          failed++;
          firstError ||= financeErrorText(e);
        }
      }
      const ok = ids.length - failed;
      if (ok) void queryClient.invalidateQueries({ queryKey: ['workbench'] });
      if (!batch) {
        message.success(label);
        setSelectedRows((prev) => prev.filter((row) => row.id !== target));
      } else {
        if (!failed) message.success(`${label}：${ok} 笔全部成功`);
        else if (!ok)
          message.error(`${label}：${failed} 笔全部失败。${firstError}`);
        else
          message.warning(
            `${label}：成功 ${ok} 笔，失败 ${failed} 笔。首个错误：${firstError}`,
          );
        setSelectedRows([]);
      }
      setBatchAction(undefined);
      setDetail(undefined);
      setDecision(undefined);
      setRemark('');
      setTxHashInput('');
      await reload();
      await reloadCards();
    } catch (e) {
      message.error(financeErrorText(e));
    } finally {
      actionInProgress.current = false;
      setActing(false);
    }
  };

  const fmtTime = (v?: string) => {
    if (!v) {
      return '-';
    }
    const d = new Date(v);
    return Number.isNaN(d.getTime()) ? v : d.toLocaleString();
  };
  const renderStatus = (value: string) => {
    const config = WD_STATUS_LABELS[value] ?? { color: 'default', text: value };
    return <Tag color={config.color}>{config.text}</Tag>;
  };
  const unavailable = (row: WithdrawOrderDto) => {
    if (walletLoading) return '正在核对热钱包。';
    if (walletError || !hotWallet) return '钱包状态读取失败，请在上方重试。';
    if (!hotWallet.configured) return '热钱包未配置，无法通过提现。';
    const currency = currencyLabel(row.currency);
    const balance = hotWallet.tokenBalances[currency];
    if (balance == null) return `${currency} 暂无可用的出款余额。`;
    if (hotWallet.usdtFloor && units(balance) < units(hotWallet.usdtFloor))
      return `${currency} 余额低于最低储备。`;
    if (units(balance) < units(row.actualAmount))
      return `${currency} 余额低于本笔净出账。`;
    if (hotWallet.minBnb && units(hotWallet.bnb) < units(hotWallet.minBnb))
      return 'BNB 不足以支付网络费用。';
    return undefined;
  };
  const blocked = current && unavailable(current);
  const batchBlock = selectedRows.map(unavailable).find(Boolean);
  const columns: ProColumns<WithdrawOrderDto>[] = [
    userIdColumn(98, 110),
    {
      sorter: { multiple: 93 },
      title: '净出账',
      dataIndex: 'actualAmount',
      width: 190,
      align: 'right',
      render: (_, row) => (
        <div style={{ fontVariantNumeric: 'tabular-nums' }}>
          <strong>{row.actualAmount}</strong>{' '}
          <Text type="secondary">{currencyLabel(row.currency)}</Text>
        </div>
      ),
    },
    {
      sorter: { multiple: 96 },
      title: '收款地址',
      dataIndex: 'toAddress',
      width: 174,
      render: (_, row) => (
        <div>
          <Text title={row.toAddress} copyable={{ text: row.toAddress }}>
            {row.toAddress.length > 17
              ? `${row.toAddress.slice(0, 8)}…${row.toAddress.slice(-7)}`
              : row.toAddress}
          </Text>
          <br />
          <Text type="secondary">{row.networkName}</Text>
        </div>
      ),
    },
    {
      sorter: { multiple: 92 },
      title: '状态',
      dataIndex: 'status',
      search: false,
      width: 86,
      render: (_, row) => renderStatus(row.status),
    },
    {
      sorter: { multiple: 95 },
      title: '总额',
      dataIndex: 'amount',
      width: 120,
      align: 'right',
    },
    {
      sorter: { multiple: 99 },
      title: '申请时间',
      dataIndex: 'creationTime',
      width: 165,
      render: (_, row) => fmtTime(row.creationTime),
    },
    {
      sorter: { multiple: 100 },
      title: '提现单号',
      dataIndex: 'id',
      width: 128,
      render: (_, row) => (
        <Link
          to={withdrawalRecordUrl(row.id)}
          aria-label={`查看提现单 ${row.id}`}
        >
          {row.id.slice(0, 8)}…
        </Link>
      ),
    },
    { title: '手续费', dataIndex: 'fee', hideInTable: true },
    { title: '币种', dataIndex: 'currency', hideInTable: true },
    { title: '链上哈希', dataIndex: 'txHash', hideInTable: true },
    { title: '审核/失败原因', dataIndex: 'failReason', hideInTable: true },
    {
      title: '操作',
      key: 'actions',
      valueType: 'option',
      width: 65,
      fixed: 'right',
      render: (_, row) => (
        <Button
          type="link"
          size="small"
          disabled={acting}
          onClick={() => setDetail(row)}
        >
          {row.status === 'Pending' ? '审核' : '详情'}
        </Button>
      ),
    },
  ];

  const withdrawalsGridScope = gridScope({
    withdrawalId,
    status: focused ? undefined : statusFilter,
  });

  const withdrawalsGrid = useProQuery<WithdrawOrderDto>(
    businessGridQueries.withdrawals,
    {
      scope: withdrawalsGridScope,
      name: '提现记录',
      remember: true,
      columns,
      kinds: {
        amount: 'decimal',
        fee: 'decimal',
        actualAmount: 'decimal',
        creationTime: 'date',
      },

      enabled: !focused,
    },
  );

  useEffect(() => {
    setSelectedRows([]);
    setBatchAction(undefined);
    setDetail(undefined);
    setDecision(undefined);
  }, [withdrawalsGrid.queryProps.params, withdrawalsGrid.error]);

  function removeInvalidSelections(rows: WithdrawOrderDto[]) {
    if (!rows.length) {
      setSelectedRows([]);
      setBatchAction(undefined);
      return;
    }
    const invalid = new Set(
      rows
        .filter((row) => {
          const prev = selectedRows.find((item) => item.id === row.id);
          return (
            prev &&
            (row.status !== 'Pending' ||
              row.userId !== prev.userId ||
              row.currency !== prev.currency ||
              row.toAddress !== prev.toAddress ||
              row.actualAmount !== prev.actualAmount ||
              row.amount !== prev.amount ||
              row.fee !== prev.fee ||
              row.networkName !== prev.networkName)
          );
        })
        .map((row) => row.id),
    );
    if (invalid.size) {
      setBatchAction(undefined);
      setSelectedRows((prev) => prev.filter((row) => !invalid.has(row.id)));
    }
  }
  const { refresh } = withdrawalsGrid;
  const reload = useCallback(
    async (background = false) => {
      if (invalidId) return;
      if (!focused) return refresh();
      const version = ++latestLoad.current;
      if (!background) setLoading(true);
      setLoadFailed(false);
      try {
        const result = await getWithdrawals({
          skipCount: 0,
          maxResultCount: 1,
          withdrawalId,
        });
        if (version !== latestLoad.current) return;
        const rows = focused
          ? result.items.filter(
              (item) => item.id.toLowerCase() === withdrawalId.toLowerCase(),
            )
          : result.items;

        if (background) {
          await loadStatus();
          if (version !== latestLoad.current) return;
        }

        setData(rows);
      } catch {
        if (version === latestLoad.current && focused && !background) {
          setData([]);
          setLoadFailed(true);
        }
      } finally {
        if (version === latestLoad.current) setLoading(false);
      }
    },
    [refresh, focused, invalidId, withdrawalId, loadStatus],
  );

  useEffect(() => {
    if (focused) void reload();
  }, [focused, reload]);
  useEffect(() => {
    reloadCards();
  }, [reloadCards]);

  useEffect(() => {
    if (!followingPayout) return;
    let active = true;
    let timer: number;
    const refresh = async () => {
      if (document.visibilityState === 'visible') {
        await reload(true);
        void queryClient.invalidateQueries({
          predicate: ({ queryKey }) =>
            queryKey[0] === 'workbench' && queryKey[4] === 'withdrawals',
          refetchType: 'none',
        });
      }
      if (active) timer = window.setTimeout(refresh, 5_000);
    };
    timer = window.setTimeout(refresh, 5_000);
    return () => {
      active = false;
      window.clearTimeout(timer);
    };
  }, [followingPayout, reload]);

  const pending = current?.status === 'Pending';
  const broadcastFailed = current?.status === 'BroadcastFailed';
  const actions = current && (pending || broadcastFailed) && (
    <Space orientation="vertical">
      {pending && blocked && <Text type="warning">{blocked}</Text>}
      <Space wrap>
        {pending && (
          <>
            <Button
              type="primary"
              disabled={acting || !!blocked}
              onClick={() => setDecision('approve')}
            >
              通过
            </Button>
            <Button
              danger
              disabled={acting}
              onClick={() => {
                setRemark('');
                setDecision('reject');
              }}
            >
              拒绝
            </Button>
          </>
        )}
        {broadcastFailed && (
          <>
            <Button disabled={acting} onClick={() => setDecision('retry')}>
              核对并重试
            </Button>
            <Button
              disabled={acting}
              onClick={() => {
                setTxHashInput(current.txHash ?? '');
                setDecision('complete');
              }}
            >
              人工完结
            </Button>
            <Button
              danger
              disabled={acting}
              onClick={() => {
                setRemark('');
                setDecision('refund');
              }}
            >
              退回余额
            </Button>
          </>
        )}
      </Space>
    </Space>
  );
  const decisionLabels = {
    approve: '通过提现',
    reject: '拒绝提现',
    refund: '退回余额',
    retry: '核对并重试',
    complete: '人工完结',
  };
  const confirmDecision = () => {
    if (!current || acting) return;
    if (pending && decision === 'approve' && !blocked)
      return submitWithdrawals(current.id, approveWithdraw, '已审批通过');
    if (pending && decision === 'reject') {
      if (!remark.trim()) return message.warning('拒绝原因必填');
      return submitWithdrawals(
        current.id,
        (id) => rejectWithdraw(id, remark.trim()),
        '已拒绝并解冻',
      );
    }
    if (!broadcastFailed) return;
    if (decision === 'retry')
      return submitWithdrawals(current.id, retryWithdraw, '已重试');
    if (decision === 'refund') {
      if (!remark.trim()) return message.warning('退款原因必填');
      return submitWithdrawals(
        current.id,
        (id) => refundWithdraw(id, remark.trim()),
        '已退回用户余额',
      );
    }
    if (decision === 'complete') {
      if (!/^0x[0-9a-fA-F]{64}$/.test(txHashInput.trim()))
        return message.warning('请输入合法的交易哈希（0x + 64 位十六进制）');
      return submitWithdrawals(
        current.id,
        (id) => completeWithdraw(id, txHashInput.trim().toLowerCase()),
        '已完结',
      );
    }
    return undefined;
  };
  return (
    <>
      <Space orientation="vertical" style={{ width: '100%' }} size={16}>
        <Card
          title="提现状态"
          size="small"
          extra={
            <Button
              size="small"
              loading={walletLoading}
              disabled={acting}
              onClick={reloadCards}
            >
              {statusError || walletError
                ? '重试提现状态与余额'
                : '刷新提现状态与余额'}
            </Button>
          }
        >
          {statusError ? (
            <Alert type="error" title="加载提现状态失败" />
          ) : status ? (
            <Space size={32} wrap>
              <Tag
                color={!status.halt && status.enabled ? 'success' : 'warning'}
              >
                {status.halt
                  ? '紧急停机中'
                  : status.enabled
                    ? '提现已开启'
                    : '提现已关闭'}
              </Tag>
              <Text>待审 {status.pendingCount}</Text>
              <Text>待广播 {status.processingCount}</Text>
              <Text>广播中 {status.broadcastingCount}</Text>
              <Text type="danger">广播失败 {status.broadcastFailedCount}</Text>
            </Space>
          ) : (
            <Spin size="small" />
          )}
          <div style={{ marginTop: 8 }}>
            {walletLoading ? (
              <Spin size="small" />
            ) : walletError ? (
              <Alert type="error" title="加载提现钱包余额失败" />
            ) : hotWallet?.configured ? (
              <Space size={24} wrap>
                <Text>
                  热钱包{' '}
                  <Text
                    copyable
                    style={{ fontFamily: 'monospace', fontSize: 11 }}
                  >
                    {hotWallet.address}
                  </Text>
                </Text>
                {Object.entries(hotWallet.tokenBalances).map(([sym, bal]) => (
                  <Text key={sym}>
                    {sym} {bal}
                  </Text>
                ))}
                <Text>BNB {hotWallet.bnb}</Text>
                {hotWallet.breakerOpen ? (
                  <Tag color="error">
                    存在储备不足或未启用的币种，请逐币种核对
                  </Tag>
                ) : (
                  <Tag color="success">币种储备达标</Tag>
                )}
              </Space>
            ) : (
              <Tag color="warning">热钱包未配置（审批与广播不可用）</Tag>
            )}
          </div>
        </Card>

        <Card
          title="提现单"
          styles={{ body: { paddingInline: 12 } }}
          extra={
            !focused && (
              <Select
                aria-label="提现状态"
                style={{ width: 140 }}
                value={statusFilter}
                onChange={setStatusFilter}
                options={[
                  { value: '', label: '全部状态' },
                  ...Object.entries(WD_STATUS_LABELS).map(([value, cfg]) => ({
                    value,
                    label: cfg.text,
                  })),
                ]}
              />
            )
          }
        >
          {focused && (
            <RecordFocus
              kind="提现"
              listPath="/collection/withdrawals?status=all"
              invalid={invalidId}
              failed={loadFailed}
              loading={loading}
              reload={reload}
              summary={
                record && (
                  <Space wrap>
                    <Text>{record.networkName}</Text>
                    <Text strong>
                      {record.amount} {currencyLabel(record.currency)}
                    </Text>
                    {renderStatus(record.status)}
                    <Text copyable>提现单号 {record.id}</Text>
                    {access.canViewMemberFunds && (
                      <>
                        <Link to={withdrawalFundsUrl(record.userId, record.id)}>
                          查看提现关联流水
                        </Link>
                        <Link to={memberFundsUrl(record.userId)}>
                          查看用户资金
                        </Link>
                      </>
                    )}
                    {record.broadcastSenderAddress && (
                      <Text copyable={{ text: record.broadcastSenderAddress }}>
                        打款钱包 {record.broadcastSenderAddress}
                      </Text>
                    )}
                    {access.canViewFinanceVouchers && (
                      <Link to={withdrawalVouchersUrl(record.id)}>
                        查看会计凭证
                      </Link>
                    )}
                  </Space>
                )
              }
            />
          )}
          {record && (
            <Space
              orientation="vertical"
              style={{ width: '100%', marginTop: 16 }}
            >
              <WithdrawalFacts row={record} />
              {actions}
            </Space>
          )}
          {!focused && (
            <>
              <div className="admin-table-toolbar">
                {withdrawalsGrid.searchBox}
              </div>
              <ProTable<WithdrawOrderDto>
                {...listDefaults}
                tableAlertRender={() => (
                  <Space wrap>
                    <Button
                      size="small"
                      type="primary"
                      disabled={acting || !!batchBlock}
                      onClick={() => setBatchAction('approve')}
                    >
                      批量通过（{selectedIds.length}）
                    </Button>
                    <Button
                      size="small"
                      danger
                      disabled={acting}
                      onClick={() => {
                        setRemark('');
                        setBatchAction('reject');
                      }}
                    >
                      批量拒绝（{selectedIds.length}）
                    </Button>
                    {batchBlock && <Text type="warning">{batchBlock}</Text>}
                  </Space>
                )}
                tableAlertOptionRender={({ onCleanSelected }) => (
                  <Button
                    size="small"
                    disabled={acting}
                    onClick={onCleanSelected}
                  >
                    清除选择
                  </Button>
                )}
                onLoad={removeInvalidSelections}
                aria-label="提现记录"
                rowKey="id"
                columns={columns}
                rowSelection={{
                  selectedRowKeys: selectedIds,
                  preserveSelectedRowKeys: true,
                  hideSelectAll: true,
                  getCheckboxProps: (row) => ({
                    disabled: row.status !== 'Pending' || acting,
                    'aria-label': `选择提现单 ${row.id}`,
                  }),
                  onChange: (_, rows) => {
                    setBatchAction(undefined);
                    setSelectedRows(rows);
                  },
                }}
                {...withdrawalsGrid.queryProps}
                scroll={{ x: 1070 }}
              />
            </>
          )}
        </Card>
      </Space>

      <Drawer
        title="提现详情"
        size={560}
        open={!!detail}
        footer={actions}
        onClose={() => {
          if (!acting) {
            setDetail(undefined);
            setDecision(undefined);
          }
        }}
      >
        {detail && (
          <Space orientation="vertical" size="middle" style={{ width: '100%' }}>
            <Space wrap>
              {renderStatus(detail.status)}
              <Text type="secondary">{fmtTime(detail.creationTime)}</Text>
            </Space>
            <WithdrawalFacts row={detail} />
            <Space wrap>
              <Link to={withdrawalRecordUrl(detail.id)}>跟踪打款进度</Link>
              {access.canViewMemberFunds && (
                <Link to={withdrawalFundsUrl(detail.userId, detail.id)}>
                  查看提现关联流水
                </Link>
              )}
              {access.canViewFinanceVouchers && (
                <Link to={withdrawalVouchersUrl(detail.id)}>查看会计凭证</Link>
              )}
            </Space>
          </Space>
        )}
      </Drawer>
      {decision && current && (
        <Modal
          open
          title={decisionLabels[decision]}
          confirmLoading={acting}
          okText={`确认${decisionLabels[decision]}`}
          okButtonProps={{
            danger: decision === 'refund' || decision === 'reject',
            disabled: decision === 'approve' && !!blocked,
          }}
          cancelText="取消"
          cancelButtonProps={{ autoFocus: true, disabled: acting }}
          onCancel={() => {
            if (!acting) setDecision(undefined);
          }}
          onOk={confirmDecision}
        >
          <WithdrawalFacts row={current} />
          {decision === 'approve' && (
            <Text type="warning">
              {blocked || '通过后将进入打款流程，请核对网络、地址及净出账。'}
            </Text>
          )}
          {decision === 'retry' && (
            <Text type="warning">
              将核验上次链上结果，符合条件时重新排队打款。
            </Text>
          )}
          {decision === 'complete' && (
            <>
              <Input
                aria-label="链上交易哈希"
                value={txHashInput}
                onChange={(event) => setTxHashInput(event.target.value)}
                placeholder="链上交易哈希（0x + 64 位十六进制）"
              />
              <Text type="secondary">
                补录时会核对原打款钱包、交易 nonce、收款地址和实际到账金额。
              </Text>
            </>
          )}
          {(decision === 'reject' || decision === 'refund') && (
            <>
              <Typography.Paragraph>
                {decision === 'reject'
                  ? '拒绝后解冻申请总额，拒绝原因会告知用户。'
                  : '请先核实链上未付出。核验通过后，净额和手续费将退回用户可用余额。'}
              </Typography.Paragraph>
              <Input.TextArea
                aria-label={decision === 'reject' ? '拒绝原因' : '退款原因'}
                value={remark}
                onChange={(event) => setRemark(event.target.value)}
                maxLength={500}
                showCount
                placeholder={
                  decision === 'reject'
                    ? '拒绝原因（必填，用户可见）'
                    : '退款原因（必填）'
                }
              />
            </>
          )}
        </Modal>
      )}
      <Modal
        title={`${batchLabel} ${selectedIds.length} 笔提现${approving ? '？' : ''}`}
        open={!!batchAction && selectedIds.length > 0 && !withdrawalsGrid.error}
        confirmLoading={acting}
        okText={batchLabel}
        width={780}
        okButtonProps={{
          danger: !approving,
          disabled: approving && !!batchBlock,
        }}
        cancelButtonProps={{ autoFocus: true, disabled: acting }}
        cancelText="取消"
        onCancel={() => {
          if (!acting) setBatchAction(undefined);
        }}
        onOk={async () => {
          if (!approving && !remark.trim()) {
            message.warning('拒绝原因必填');
            return;
          }
          if (
            !batchAction ||
            withdrawalsGrid.error ||
            (approving && batchBlock)
          )
            return;
          await submitWithdrawals(
            selectedIds,
            approving
              ? approveWithdraw
              : (id) => rejectWithdraw(id, remark.trim()),
            batchLabel,
          );
        }}
      >
        <Typography.Paragraph strong>
          {approving ? '合计净出账' : '合计解冻'}{' '}
          {batchTotals(selectedRows, approving ? 'actualAmount' : 'amount')}
        </Typography.Paragraph>
        <Table<WithdrawOrderDto>
          size="small"
          rowKey="id"
          dataSource={selectedRows}
          pagination={false}
          scroll={{ x: 615, y: 290 }}
          columns={[
            {
              title: '用户与提现单号',
              width: 195,
              render: (_, row) => (
                <>
                  <UserNameWithId id={row.userId} name={row.userDisplayName} />
                  <br />
                  <Text type="secondary" copyable>
                    {row.id}
                  </Text>
                </>
              ),
            },
            {
              title: '网络与收款地址',
              width: 235,
              render: (_, row) => (
                <div style={{ overflowWrap: 'anywhere' }}>
                  {row.networkName}
                  <br />
                  <Text copyable>{row.toAddress}</Text>
                </div>
              ),
            },
            {
              title: approving ? '净出账' : '解冻总额',
              align: 'right',
              render: (_, row) => (
                <>
                  {approving ? row.actualAmount : row.amount}{' '}
                  {currencyLabel(row.currency)}
                  <br />
                  <Text type="secondary">手续费 {row.fee}</Text>
                </>
              ),
            },
          ]}
        />
        {approving && batchBlock && <Text type="warning">{batchBlock}</Text>}
        {approving ? (
          '逐单检查待审状态和余额。已处理或检查未通过的单据会跳过，其余单据继续审核。'
        ) : (
          <>
            <Input.TextArea
              value={remark}
              onChange={(e) => setRemark(e.target.value)}
              maxLength={500}
              showCount
              placeholder="拒绝原因（必填，应用于所选全部提现单）"
            />
            <Text type="secondary" style={{ display: 'block', marginTop: 8 }}>
              同一原因将应用于所选 {selectedIds.length}{' '}
              笔；逐单执行并解冻，失败的单保持待审。
            </Text>
          </>
        )}
      </Modal>
    </>
  );
}

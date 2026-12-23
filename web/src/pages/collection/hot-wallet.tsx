import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  Card,
  Descriptions,
  Input,
  Modal,
  Select,
  Space,
  Spin,
  Tag,
  Tooltip,
  Typography,
} from 'antd';
import { useCallback, useEffect, useRef, useState } from 'react';
import { businessGridQueries, gridScope } from '@/abp/businessGrid';
import { onChainHotWalletChanged } from '@/abp/chainSignalR';
import { financeErrorText } from '@/abp/finance';
import {
  ackHotWalletTxn,
  getHotWallet,
  getHotWalletWatchStatus,
  getWithdrawStatus,
  type HotWalletTxnDto,
  type HotWalletWatchStatusDto,
  HW_DIRECTION_LABELS,
  HW_TXN_STATUS_LABELS,
  type WithdrawHotWalletStatusDto,
  type WithdrawStatusDto,
} from '@/abp/withdrawal';
import { pageBreadcrumb } from '@/components/PageHelp';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

import ChainConnectionTag from './ChainConnectionTag';
import { trailingRefresh } from './use-chain-record-refresh';

const { Text } = Typography;

export default function HotWalletWatchPage({
  embedded = false,
}: {
  embedded?: boolean;
} = {}) {
  const access = useAccess();
  const { message } = App.useApp();
  const cardRefresh = useRef<ReturnType<typeof trailingRefresh> | undefined>(
    undefined,
  );
  const [statusFilter, setStatusFilter] = useState<string | undefined>();
  const [directionFilter, setDirectionFilter] = useState<string | undefined>();
  const [watch, setWatch] = useState<HotWalletWatchStatusDto | null>();
  const [hotWallet, setHotWallet] =
    useState<WithdrawHotWalletStatusDto | null>();
  const [status, setStatus] = useState<WithdrawStatusDto | null>();
  const [ackTarget, setAckTarget] = useState<HotWalletTxnDto>();
  const [ackNote, setAckNote] = useState('');
  const [acting, setActing] = useState(false);

  const reloadCards = useCallback(() => cardRefresh.current?.run(), []);

  useEffect(() => {
    const controller = new AbortController();
    const { signal } = controller;
    async function read<T>(
      request: Promise<T>,
      update: (value: T | null) => void,
    ) {
      const result = await request.catch(() => null);
      if (!signal.aborted) update(result);
    }
    const refresh = trailingRefresh(async () => {
      await Promise.all([
        read(getHotWalletWatchStatus(signal), setWatch),
        read(getHotWallet(signal), setHotWallet),
        read(getWithdrawStatus(signal), setStatus),
      ]);
    });
    cardRefresh.current = refresh;
    void refresh.run();
    return () => {
      refresh.stop();
      controller.abort();
      cardRefresh.current = undefined;
    };
  }, []);

  const doAck = async () => {
    if (!ackTarget) return;
    setActing(true);
    try {
      await ackHotWalletTxn(ackTarget.id, ackNote.trim() || undefined);
      message.success('已确认（终态留痕）');
      setAckTarget(undefined);
      setAckNote('');
      hotWalletGrid.refresh();
      await reloadCards();
    } catch (e) {
      message.error(financeErrorText(e));
    } finally {
      setActing(false);
    }
  };

  const fmtTime = (v?: string) => {
    if (!v) return '-';
    const d = new Date(v);
    return Number.isNaN(d.getTime()) ? v : d.toLocaleString();
  };
  const columns: ProColumns<HotWalletTxnDto>[] = [
    {
      sorter: { multiple: 100 },
      title: '时间',
      dataIndex: 'creationTime',
      width: 150,
      render: (_, row) => fmtTime(row.creationTime),
    },
    { sorter: { multiple: 99 }, title: '代币', dataIndex: 'symbol', width: 70 },
    {
      sorter: { multiple: 98 },
      title: '方向',
      dataIndex: 'direction',
      search: false,
      width: 60,
      render: (_, row) => {
        const cfg = HW_DIRECTION_LABELS[row.direction] ?? {
          color: 'default',
          text: row.direction,
        };
        return <Tag color={cfg.color}>{cfg.text}</Tag>;
      },
    },
    {
      sorter: { multiple: 97 },
      title: '对手方',
      dataIndex: 'counterparty',
      width: 150,
      ellipsis: true,
      render: (_: unknown, row: HotWalletTxnDto) => {
        const addr = row.direction === 'Out' ? row.to : row.from;
        return (
          <Tooltip title={addr}>
            <Text
              copyable={{ text: addr }}
              style={{ fontFamily: 'monospace', fontSize: 11 }}
            >
              {`${addr.slice(0, 10)}...${addr.slice(-6)}`}
            </Text>
          </Tooltip>
        );
      },
    },
    {
      sorter: { multiple: 96 },
      title: '金额',
      dataIndex: 'amount',
      width: 120,
      align: 'right' as const,
      render: (_, row) =>
        row.amount ?? (
          <Tooltip title={`RawAmount: ${row.rawAmount}`}>
            <Text type="warning">超精度</Text>
          </Tooltip>
        ),
    },
    {
      sorter: { multiple: 95 },
      title: '状态',
      dataIndex: 'status',
      search: false,
      width: 110,
      render: (_, row) => {
        const cfg = HW_TXN_STATUS_LABELS[row.status] ?? {
          color: 'default',
          text: row.status,
        };
        return <Tag color={cfg.color}>{cfg.text}</Tag>;
      },
    },
    {
      sorter: { multiple: 94 },
      title: '匹配提现单',
      dataIndex: 'matchedWithdrawId',
      width: 130,
      render: (_, row) =>
        row.matchedWithdrawId ? (
          <Tooltip title={row.matchedWithdrawId}>
            <Text
              style={{ fontFamily: 'monospace', fontSize: 11 }}
            >{`${row.matchedWithdrawId.slice(0, 8)}...`}</Text>
          </Tooltip>
        ) : (
          '-'
        ),
    },
    {
      sorter: { multiple: 93 },
      title: '交易哈希',
      dataIndex: 'txHash',
      width: 160,
      ellipsis: true,
      render: (_, row) => (
        <Text
          copyable={{ text: row.txHash }}
          style={{ fontFamily: 'monospace', fontSize: 11 }}
        >
          {`${row.txHash.slice(0, 12)}...${row.txHash.slice(-6)}`}
        </Text>
      ),
    },
    {
      sorter: { multiple: 92 },
      title: '区块',
      dataIndex: 'blockNumber',
      width: 90,
    },
    {
      sorter: { multiple: 91 },
      title: '确认留痕',
      dataIndex: 'ackedBy',
      width: 160,
      ellipsis: true,
      render: (_, row) =>
        row.ackedBy ? (
          <Tooltip title={`${row.ackNote ?? ''}（${fmtTime(row.ackedAt)}）`}>
            {`${row.ackedBy} · ${fmtTime(row.ackedAt)}`}
          </Tooltip>
        ) : (
          '-'
        ),
    },
    {
      title: '操作',
      width: 100,
      fixed: 'right' as const,
      render: (_: unknown, row: HotWalletTxnDto) =>
        row.status === 'Anomaly' ? (
          <Button
            size="small"
            type="primary"
            danger
            onClick={() => {
              setAckTarget(row);
              setAckNote('');
            }}
          >
            确认已知
          </Button>
        ) : (
          <Text type="secondary">—</Text>
        ),
    },
  ];

  const hotWalletGridScope = gridScope({
    status: statusFilter,
    direction: directionFilter,
  });
  const hotWalletGrid = useProQuery<HotWalletTxnDto>(
    businessGridQueries.hotWallet,
    {
      scope: hotWalletGridScope,
      name: '热钱包流水',
      remember: true,
      columns,
      kinds: {
        amount: 'decimal',
        blockNumber: 'number',
        creationTime: 'date',
      },
    },
  );
  const { refresh } = hotWalletGrid;
  useEffect(() => {
    let timer: ReturnType<typeof setTimeout> | null = null;
    const offHotWallet = onChainHotWalletChanged(() => {
      if (timer != null) {
        clearTimeout(timer);
      }
      timer = setTimeout(() => {
        timer = null;
        refresh();
        reloadCards();
      }, 3000);
    });
    return () => {
      if (timer != null) {
        clearTimeout(timer);
      }
      offHotWallet();
    };
  }, [refresh, reloadCards]);
  const content = (
    <>
      <Space orientation="vertical" style={{ width: '100%' }} size={16}>
        <Alert
          type="info"
          showIcon
          title="提现钱包出账按交易哈希与提现单核对。请先在链上核实未匹配的出账，再确认异常。转入为外部补币。"
        />
        <Card title="监控状态" size="small" extra={<ChainConnectionTag />}>
          {watch ? (
            <Space size={32} wrap>
              {watch.anomalyOpenCount > 0 ? (
                <Tag color="error">
                  未处置异常出账 {watch.anomalyOpenCount} 笔
                </Tag>
              ) : (
                <Tag color="success">无未处置异常</Tag>
              )}
              {watch.tokens.map((t) => (
                <Text key={t.symbol}>
                  {t.symbol} 游标{' '}
                  <Text style={{ fontFamily: 'monospace' }}>
                    {t.lastScannedBlock?.toLocaleString() ?? '未首跑'}
                  </Text>
                  {t.lastError ? (
                    <Tag color="warning" style={{ marginLeft: 8 }}>
                      上轮失败
                    </Tag>
                  ) : null}{' '}
                  · {fmtTime(t.lastScanAt)}
                </Text>
              ))}
            </Space>
          ) : watch === null ? (
            <Text type="danger">监控状态读取失败</Text>
          ) : (
            <Spin size="small" />
          )}
          <div style={{ marginTop: 8 }}>
            {hotWallet?.configured ? (
              <Space size={24} wrap>
                <Text>
                  提现钱包{' '}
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
                  <Tag color="error">熔断中</Tag>
                ) : (
                  <Tag color="success">偿付正常</Tag>
                )}
                {status === null && <Text type="danger">提现状态读取失败</Text>}
                {status && (
                  <Text>
                    待审 {status.pendingCount} · 待广播 {status.processingCount}
                  </Text>
                )}
              </Space>
            ) : hotWallet === undefined ? (
              <Spin size="small" />
            ) : hotWallet === null ? (
              <Text type="danger">提现钱包状态读取失败</Text>
            ) : (
              <Tag color="warning">提现钱包未配置</Tag>
            )}
          </div>
        </Card>

        <Card title="提现钱包流水">
          <div className="admin-table-toolbar">
            {hotWalletGrid.searchBox}
            <Space wrap>
              <Select
                aria-label="流水状态"
                placeholder="状态"
                allowClear
                style={{ width: 130 }}
                value={statusFilter}
                onChange={setStatusFilter}
                options={Object.entries(HW_TXN_STATUS_LABELS).map(
                  ([value, cfg]) => ({
                    value,
                    label: cfg.text,
                  }),
                )}
              />
              <Select
                aria-label="流水方向"
                placeholder="方向"
                allowClear
                style={{ width: 90 }}
                value={directionFilter}
                onChange={setDirectionFilter}
                options={Object.entries(HW_DIRECTION_LABELS).map(
                  ([value, cfg]) => ({
                    value,
                    label: cfg.text,
                  }),
                )}
              />
            </Space>
          </div>
          <ProTable<HotWalletTxnDto>
            {...listDefaults}
            aria-label="热钱包流水"
            rowKey="id"
            columns={columns}
            {...hotWalletGrid.queryProps}
          />
        </Card>
      </Space>

      <Modal
        title={`确认已知（${ackTarget?.txHash.slice(0, 10)}...）`}
        open={!!ackTarget}
        confirmLoading={acting}
        okText="确认"
        cancelText="取消"
        onCancel={() => setAckTarget(undefined)}
        onOk={doAck}
      >
        <Descriptions column={1} size="small" style={{ marginBottom: 12 }}>
          <Descriptions.Item label="金额">
            {ackTarget?.amount ?? ackTarget?.rawAmount} {ackTarget?.symbol}
          </Descriptions.Item>
          <Descriptions.Item label="对手方">
            <Text style={{ fontFamily: 'monospace', fontSize: 11 }}>
              {ackTarget
                ? ackTarget.direction === 'Out'
                  ? ackTarget.to
                  : ackTarget.from
                : ''}
            </Text>
          </Descriptions.Item>
        </Descriptions>
        <Input.TextArea
          value={ackNote}
          onChange={(e) => setAckNote(e.target.value)}
          maxLength={500}
          showCount
          placeholder="核实备注（如：运营手动转出至冷钱包）"
        />
        <Text type="secondary" style={{ display: 'block', marginTop: 8 }}>
          确认后终态留痕（操作人/时间/备注）；请先在区块链浏览器核实该笔转账的来龙去脉。
        </Text>
      </Modal>
    </>
  );
  if (embedded) return content;
  return (
    <PageContainer
      title="提现钱包监控"
      breadcrumb={pageBreadcrumb(
        '钱包与链网',
        '提现钱包监控',
        '检查提现钱包的余额和运行状态，排查打款异常。',
      )}
      extra={
        <Space wrap>
          {access.canViewCollections && (
            <Link to="/collection/dashboard">返回链上监控</Link>
          )}
          {access.canAdminWithdrawals && (
            <Link to="/collection/withdrawals">返回提现审核与打款</Link>
          )}
        </Space>
      }
    >
      {content}
    </PageContainer>
  );
}

import { PlusOutlined } from '@ant-design/icons';
import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { history, Link, useAccess, useLocation, useModel } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  Card,
  DatePicker,
  Form,
  Input,
  Modal,
  Select,
  Space,
  Tabs,
  Tag,
  Timeline,
  Tooltip,
  Typography,
} from 'antd';
import type React from 'react';
import { useEffect, useRef, useState } from 'react';
import { businessGridQueries, gridScope } from '@/abp/businessGrid';
import {
  BALANCE_ACTION_LABELS,
  type BalanceTxnDto,
  getMyBalances,
  type MyBalanceDto,
} from '@/abp/collection';
import {
  adminGetOrder,
  cancelOrder,
  createOrder,
  currencyLabel,
  getOrder,
  getOrderRefsByBalanceTxn,
  type OrderDto,
  PAY_CHANNEL_META,
  PAY_METHOD_GROUPS,
  payChannelLabel,
  startPay,
} from '@/abp/ordering';
import {
  ConfigurationLink,
  ConfigurationPage,
  useConfigurationLocation,
} from '@/components/ContextConfiguration';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import UserNameWithId, { userIdColumn } from '@/components/UserNameWithId';

import { useModuleEnabled } from '@/hooks/useModuleAvailability';
import { uuidPattern } from '@/utils/uuid';
import {
  depositRecordUrl,
  memberFundsUrl,
  orderRecordUrl,
  paymentRecordUrl,
} from '@/pages/collection/record-links';
import { isNotFound } from '@/requestErrorConfig';
import { SettingsForm } from '../settings/channel';

const STATUS_TAGS: Record<string, { color: string; text: string }> = {
  PendingPayment: { color: 'processing', text: '待支付' },
  Paid: { color: 'success', text: '已支付' },
  Closed: { color: 'default', text: '已关闭' },
  Fulfilled: { color: 'purple', text: '已履约' },
};

const CLOSE_REASON_LABELS: Record<string, string> = {
  UserCancel: '用户取消',
  Expired: '超时未付',
};

const fmtTime = (v?: string | null) => (v ? new Date(v).toLocaleString() : '-');

const orderTypeOptions = [
  { value: 'Business', label: '业务订单' },
  { value: 'TopUp', label: '账户充值' },
] as const;

function orderStatusTag(order: OrderDto) {
  const tag =
    order.orderType === 'TopUp' && order.status === 'Paid'
      ? { color: 'success', text: '已入账' }
      : (STATUS_TAGS[order.status] ?? { color: 'default', text: order.status });
  return <Tag color={tag.color}>{tag.text}</Tag>;
}

function orderSubject(order: OrderDto) {
  return order.orderType === 'TopUp' ? '账户充值' : order.subject;
}

function orderNumberColumn(): ProColumns<OrderDto> {
  return {
    sorter: { multiple: 100 },
    title: '订单号',
    dataIndex: 'orderNo',
    width: 190,
    ellipsis: true,
    render: (_, order) => (
      <div style={{ minWidth: 0 }}>
        <Typography.Text
          style={{ maxWidth: 170 }}
          ellipsis={{ tooltip: order.orderNo }}
          copyable={{ text: order.orderNo }}
        >
          {order.orderNo}
        </Typography.Text>
        <br />
        <Typography.Text
          type="secondary"
          style={{ maxWidth: 170 }}
          ellipsis={{ tooltip: order.subject }}
        >
          {orderSubject(order)}
        </Typography.Text>
      </div>
    ),
  };
}

const TX_HASH_RE = /^0x[0-9a-fA-F]{64}$/;

type PaymentCredential = { method: string; value: string };

function stripeCheckoutUrl(payload: string): string | undefined {
  try {
    const url = new URL(payload);
    if (
      url.origin === 'https://checkout.stripe.com' &&
      !url.username &&
      !url.password
    ) {
      return url.href;
    }
  } catch {
    return undefined;
  }
  return undefined;
}

const TxHashLink: React.FC<{ txHash?: string | null }> = ({ txHash }) =>
  txHash && TX_HASH_RE.test(txHash) ? (
    <Typography.Link
      copyable={{ text: txHash }}
      href={`https://bscscan.com/tx/${txHash}`}
      target="_blank"
      rel="noopener noreferrer"
      style={{ fontFamily: 'monospace', fontSize: 12 }}
    >
      {`${txHash.slice(0, 10)}...${txHash.slice(-8)}`}
    </Typography.Link>
  ) : txHash ? (
    <Typography.Text style={{ fontFamily: 'monospace', fontSize: 12 }}>
      {txHash}
    </Typography.Text>
  ) : (
    '-'
  );

const OrderDetailFacts: React.FC<{ order: OrderDto }> = ({ order }) => {
  const access = useAccess();
  const { search } = useLocation();
  const collectionId =
    PAY_CHANNEL_META[order.payChannel ?? '']?.category === 'Balance'
      ? undefined
      : order.collectionId;
  const balanceTxnId = order.balanceTxnId;

  function renderCollection(id: string) {
    return access.canViewCollectionPayments ? (
      <Link
        to={paymentRecordUrl(id)}
        state={{ orderSearch: search }}
        aria-label={`查看渠道收款单 ${id}`}
      >
        查看渠道收款单
      </Link>
    ) : (
      <Typography.Text copyable={{ text: id }}>渠道收款单 {id}</Typography.Text>
    );
  }

  return (
    <>
      {!order.paidAt && order.channelTradeNo && (
        <Typography.Paragraph style={{ marginBottom: 4 }} type="secondary">
          渠道单号：
          <Typography.Text copyable={{ text: order.channelTradeNo }}>
            {order.channelTradeNo}
          </Typography.Text>
        </Typography.Paragraph>
      )}
      {collectionId && (
        <Typography.Paragraph style={{ marginBottom: 4 }}>
          {renderCollection(collectionId)}
        </Typography.Paragraph>
      )}
      {balanceTxnId && (
        <Typography.Paragraph style={{ marginBottom: 4 }}>
          {access.canViewMemberFunds && order.userId ? (
            <Link
              to={memberFundsUrl(order.userId, balanceTxnId)}
              aria-label={`查看余额流水 ${balanceTxnId}`}
            >
              查看余额流水
            </Link>
          ) : (
            <Typography.Text copyable={{ text: balanceTxnId }}>
              余额流水 {balanceTxnId}
            </Typography.Text>
          )}
        </Typography.Paragraph>
      )}
      {order.anomalyLines?.length ? (
        <ul style={{ margin: 0, paddingLeft: 16 }}>
          {order.anomalyLines.map((line) => (
            <li key={line.id}>
              {fmtTime(line.creationTime)} · {line.amount ?? '-'}{' '}
              {line.currency ?? ''} ·{' '}
              {line.channelTradeNo &&
                line.channelTradeNo !== order.channelTradeNo && (
                  <>
                    <Typography.Text copyable>
                      {line.channelTradeNo}
                    </Typography.Text>{' '}
                    ·{' '}
                  </>
                )}
              {line.note}
              {line.collectionId && (
                <> · {renderCollection(line.collectionId)}</>
              )}
            </li>
          ))}
        </ul>
      ) : (
        <Typography.Text type="secondary">无异常/退款明细</Typography.Text>
      )}
    </>
  );
};

const OrderTimeline: React.FC<{ order: OrderDto }> = ({ order }) => {
  const items = [
    order.creationTime && {
      color: 'blue',
      content: `创建 · ${fmtTime(order.creationTime)}`,
    },
    order.paidAt && {
      color: 'green',
      content: (
        <>
          {order.orderType === 'TopUp' ? '充值入账' : '支付'} ·{' '}
          {fmtTime(order.paidAt)}
          {order.channelTradeNo ? (
            <div>
              渠道单号{' '}
              <Typography.Text copyable>{order.channelTradeNo}</Typography.Text>
            </div>
          ) : (
            order.orderType !== 'TopUp' &&
            PAY_CHANNEL_META[order.payChannel ?? '']?.category === 'Balance' &&
            ' · 余额支付'
          )}
        </>
      ),
    },
    order.fulfilledAt && {
      color: 'purple',
      content: `履约 · ${fmtTime(order.fulfilledAt)}`,
    },
    order.status === 'Closed' && {
      color: 'gray',
      content: `关闭 · ${fmtTime(order.closedAt ?? order.expiresAt)} · ${
        CLOSE_REASON_LABELS[order.closeReason ?? ''] ?? order.closeReason ?? ''
      }${order.closedAt ? '' : '（截止时间，实际关闭时刻未记录）'}`,
    },
  ].filter(Boolean) as { color: string; content: React.ReactNode }[];
  return <Timeline items={items} style={{ margin: '8px 0 0' }} />;
};

export default function OrderingPage() {
  const access = useAccess();
  const { setting, link } = useConfigurationLocation();
  const search = new URLSearchParams(useLocation().search);
  const orderType =
    search.has('balanceTxnId') ||
    search.has('userId') ||
    search.get('orderType') === 'TopUp'
      ? 'TopUp'
      : 'Business';
  const canViewRecords = access.canViewOwnOrders || access.canViewAllOrders;
  const canConfigure = access.canManagePaymentSettings;

  if (canConfigure && (setting || !canViewRecords)) {
    const balance = setting === 'balance';
    return (
      <ConfigurationPage
        parent="订单管理"
        title={balance ? '余额支付规则' : '订单与报价规则'}
        help={
          balance
            ? '设置使用账户余额支付订单的条件。'
            : '设置订单和报价的有效期等下单规则。'
        }
        returnTo={canViewRecords ? link() : undefined}
      >
        <Space style={{ marginBottom: 12 }} size="middle">
          <ConfigurationLink to={link('rules')}>订单与报价</ConfigurationLink>
          <ConfigurationLink to={link('balance')}>余额支付</ConfigurationLink>
        </Space>
        <SettingsForm
          key={balance ? 'balance' : 'rules'}
          path={balance ? '/collection/settings' : '/collection/order-settings'}
        />
      </ConfigurationPage>
    );
  }

  return canViewRecords ? (
    <OrderRecords
      key={orderType}
      orderType={orderType}
      configurationPath={canConfigure ? link('rules') : undefined}
    />
  ) : null;
}

function OrderRecords({
  configurationPath,
  orderType,
}: {
  configurationPath?: string;
  orderType: 'TopUp' | 'Business';
}) {
  const access = useAccess();
  const { initialState } = useModel('@@initialState');
  const currentUserId = initialState?.currentUser?.userid;
  const acceptsOrders = useModuleEnabled('Orders');
  const acceptsPayments = useModuleEnabled('Collection');
  const canStartPayment = acceptsOrders && acceptsPayments;
  const { pathname, search } = useLocation();
  const query = new URLSearchParams(search);
  const view = query.get('view');
  const lookupBalanceTxnId = query.get('balanceTxnId');
  const lookupUserId = query.get('userId');
  const hasTopUpLookup = lookupBalanceTxnId !== null || lookupUserId !== null;
  const personalAllowed = access.canViewOwnOrders;
  const showAll =
    access.canViewAllOrders &&
    (hasTopUpLookup || view === 'all' || !personalAllowed || !view);
  const activeTab = showAll
    ? 'all'
    : view === 'txns' && !hasTopUpLookup
      ? 'txns'
      : 'orders';
  const requestedId = query.get('orderId');
  const invalidOrderLink =
    requestedId !== null && !uuidPattern.test(requestedId);
  const canViewLookupOwner =
    showAll ||
    (personalAllowed &&
      currentUserId &&
      currentUserId.toLowerCase() === lookupUserId?.toLowerCase());
  const invalidTopUpLookup =
    hasTopUpLookup &&
    !(
      lookupBalanceTxnId &&
      uuidPattern.test(lookupBalanceTxnId) &&
      lookupUserId &&
      uuidPattern.test(lookupUserId) &&
      canViewLookupOwner
    );
  const isTopUpView = orderType === 'TopUp';
  const hasAnomaly =
    showAll && !isTopUpView && query.get('hasAnomaly') === 'true';
  const recordsKey = `${orderType}:${hasAnomaly}:${lookupUserId ?? ''}:${lookupBalanceTxnId ?? ''}`;
  const { message, modal } = App.useApp();
  const [createOpen, setCreateOpen] = useState(false);
  const [creating, setCreating] = useState(false);
  const createInFlight = useRef(false);
  const [payTarget, setPayTarget] = useState<OrderDto | null>(null);
  const [payMethod, setPayMethod] = useState<string>('WechatNative');
  const [payCredential, setPayCredential] = useState<PaymentCredential | null>(
    null,
  );
  const [paying, setPaying] = useState(false);
  const payInFlight = useRef(false);
  const [balances, setBalances] = useState<MyBalanceDto[]>([]);
  const [form] = Form.useForm<{ subject: string; amount: string }>();

  const reload = () => {
    myOrdersGrid.refresh();
    ordersGrid.refresh();
    myTxnsGrid.refresh();
  };

  useEffect(() => {
    if (!personalAllowed || activeTab === 'all') return;
    getMyBalances()
      .then(setBalances)
      .catch(() => {});
  }, [personalAllowed, activeTab]);

  const submitCreate = async () => {
    if (!acceptsOrders) return;
    if (createInFlight.current) return;
    createInFlight.current = true;
    setCreating(true);
    try {
      const values = await form.validateFields().catch(() => undefined);
      if (!values) return;
      await createOrder(values);
      message.success('订单已创建');
      setCreateOpen(false);
      form.resetFields();
      reload();
    } catch (error) {
      if (isNotFound(error)) message.error('创建订单接口暂不可用');
    } finally {
      createInFlight.current = false;
      setCreating(false);
    }
  };

  const closePayment = () => {
    if (payInFlight.current) return;
    setPayTarget(null);
    setPayCredential(null);
  };

  const copyPayment = async () => {
    if (!payCredential) return;
    try {
      await navigator.clipboard.writeText(payCredential.value);
      message.success('支付凭据已复制');
    } catch {
      message.error('复制失败，请手动选中并复制支付凭据');
    }
  };

  const submitPay = async () => {
    if (!canStartPayment || !payTarget || payCredential || payInFlight.current)
      return;
    payInFlight.current = true;
    setPaying(true);
    try {
      const result = await startPay(payTarget.id, payMethod);
      switch (result.outcome) {
        case 'ChannelCreated':
          if (result.channelPayload) {
            setPayCredential({
              method: payMethod,
              value: result.channelPayload,
            });
          } else {
            message.info('暂未取得支付凭据，请确认订单状态后重试');
          }
          break;
        case 'BalancePaid':
          message.success('余额支付成功');
          setPayTarget(null);
          break;
        case 'AlreadyCompleted':
          message.info('该订单已支付');
          setPayTarget(null);
          break;
        case 'Closed':
          message.warning('订单已关闭');
          setPayTarget(null);
          break;
      }
    } catch (error) {
      if (isNotFound(error)) message.error('订单不存在，请刷新后重试');
    } finally {
      payInFlight.current = false;
      setPaying(false);
      reload();
    }
  };

  const checkoutUrl =
    payCredential?.method === 'StripeCheckout'
      ? stripeCheckoutUrl(payCredential.value)
      : undefined;

  const doCancel = (order: OrderDto) => {
    modal.confirm({
      title: `取消订单 ${order.orderNo}？`,
      content: '确认取消后，此订单将关闭。若已完成付款，请先查看订单状态。',
      okText: '确认取消',
      cancelText: '返回',
      onOk: async () => {
        const result = await cancelOrder(order.id);
        if (result.status === 'Closed') {
          message.success('订单已关闭');
        } else if (result.status === 'Paid' || result.status === 'Fulfilled') {
          message.info('订单已支付，请查看订单详情');
        } else {
          message.warning('订单未取消，请刷新后查看状态');
        }
        reload();
      },
    });
  };

  const headerTitle = (
    <Space>
      {balances.map((b) => (
        <Tag key={b.currency} color={b.currency === 'Usdt' ? 'green' : 'blue'}>
          {currencyLabel(b.currency)} 余额 {b.balance}
        </Tag>
      ))}
    </Space>
  );

  const [txnRange, setTxnRange] = useState<[string | null, string | null]>([
    null,
    null,
  ]);
  const [orderDetail, setOrderDetail] = useState<OrderDto | null>(null);
  const [detailError, setDetailError] = useState<string>();
  useEffect(() => {
    setOrderDetail(null);
    setDetailError(undefined);
    if (!requestedId || invalidOrderLink) return;
    let active = true;
    const getDetails = showAll ? adminGetOrder : getOrder;
    getDetails(requestedId)
      .then((order) => {
        if (!active) return;
        if (order?.id?.toLowerCase() === requestedId.toLowerCase())
          setOrderDetail(order);
        else setDetailError('未找到该订单');
      })
      .catch((error: unknown) => {
        if (active)
          setDetailError(
            isNotFound(error) ? '未找到该订单' : '加载订单详情失败',
          );
      });
    return () => {
      active = false;
    };
  }, [requestedId, showAll, invalidOrderLink]);

  function closeOrderDetail() {
    setOrderDetail(null);
    setDetailError(undefined);
    if (requestedId !== null) {
      const next = new URLSearchParams(search);
      next.delete('orderId');
      history.replace(next.size ? `${pathname}?${next}` : pathname);
    }
  }

  const orderTypeSelect = (
    <Select<'Business' | 'TopUp'>
      key="order-type"
      aria-label="订单类型"
      value={orderType}
      options={[...orderTypeOptions]}
      onChange={(value) => {
        const next = new URLSearchParams(search);
        if (value === 'Business') next.delete('orderType');
        else next.set('orderType', value);
        next.delete('hasAnomaly');
        next.delete('orderId');
        next.delete('balanceTxnId');
        next.delete('userId');
        history.push(next.size ? `${pathname}?${next}` : pathname);
      }}
    />
  );

  function detailHref(orderId: string) {
    const next = new URLSearchParams(search);
    next.delete('orderId');
    if (!next.has('view')) next.set('view', activeTab);
    return `${orderRecordUrl(orderId)}&${next}`;
  }

  function renderDetailsLink(order: OrderDto) {
    return (
      <Link to={detailHref(order.id)} aria-label={`查看订单 ${order.orderNo}`}>
        详情
      </Link>
    );
  }
  const [txnRefs, setTxnRefs] = useState<
    Record<string, { orderId: string; orderNo: string }>
  >({});

  const orderLookupTxnId = (t: BalanceTxnDto) =>
    t.action === 'DebitReverse' ? (t.refTxnId ?? t.id) : t.id;

  const txnOrderRef = (t: BalanceTxnDto) =>
    txnRefs[orderLookupTxnId(t)] ?? null;

  const txnColumns: ProColumns<BalanceTxnDto>[] = [
    {
      sorter: { multiple: 100 },
      title: '时间',
      dataIndex: 'creationTime',
      width: 170,
      render: (_, t) => fmtTime(t.creationTime),
    },
    {
      sorter: { multiple: 99 },
      title: '类型',
      dataIndex: 'action',
      width: 110,
      render: (_, t) => {
        const cfg = BALANCE_ACTION_LABELS[t.action];
        return cfg ? <Tag color={cfg.color}>{cfg.text}</Tag> : t.action;
      },
    },
    {
      sorter: { multiple: 98 },
      title: '金额',
      dataIndex: 'amount',
      width: 150,
      render: (_, t) => (
        <Typography.Text
          style={{ fontFamily: 'monospace' }}
          type={t.amount.startsWith('-') ? 'danger' : 'success'}
        >
          {t.amount}
        </Typography.Text>
      ),
    },
    {
      sorter: { multiple: 97 },
      title: '币种',
      dataIndex: 'currency',
      width: 80,
      render: (_, t) => currencyLabel(t.currency),
    },
    {
      sorter: { multiple: 96 },
      title: '变动后余额',
      dataIndex: 'balanceAfter',
      width: 140,
      render: (_, t) => (
        <Typography.Text style={{ fontFamily: 'monospace' }}>
          {t.balanceAfter}
        </Typography.Text>
      ),
    },
    {
      title: '关联单据',
      key: 'orderRef',
      width: 200,
      render: (_, t) => {
        const ref = txnOrderRef(t);
        const depositId = t.depositOrderId;
        if (!ref && !depositId) return '-';
        return (
          <Space wrap>
            {ref && <Link to={detailHref(ref.orderId)}>{ref.orderNo}</Link>}
            {depositId &&
              (access.canViewDepositRecords ? (
                <Link
                  to={depositRecordUrl(depositId)}
                  aria-label={`查看充值单 ${depositId}`}
                >
                  充值记录
                </Link>
              ) : (
                <Typography.Text copyable={{ text: depositId }}>
                  充值单 {depositId}
                </Typography.Text>
              ))}
          </Space>
        );
      },
    },
    {
      sorter: { multiple: 95 },
      title: '链上凭证',
      dataIndex: 'txHash',
      width: 170,
      render: (_, t) => <TxHashLink txHash={t.txHash} />,
    },
  ];

  const myTxnsGridScope = gridScope({
    fromTime: txnRange[0],
    toTime: txnRange[1],
  });
  const myTxnsGrid = useProQuery<BalanceTxnDto>(
    async (input, signal, scope) => {
      const result = await businessGridQueries.myTxns(input, signal, scope);
      if (signal.aborted || !result.items.length) return result;
      const refs = await getOrderRefsByBalanceTxn(
        result.items.map(orderLookupTxnId),
        signal,
      ).catch(() => []);
      if (!signal.aborted)
        setTxnRefs((previous) => ({
          ...previous,
          ...Object.fromEntries(
            refs.map((r) => [
              r.balanceTxnId,
              { orderId: r.orderId, orderNo: r.orderNo },
            ]),
          ),
        }));
      return result;
    },
    {
      scope: myTxnsGridScope,
      name: '我的余额流水',
      remember: true,
      columns: txnColumns,
      kinds: {
        amount: 'decimal',
        balanceAfter: 'decimal',
        creationTime: 'date',
      },
    },
  );
  const myOrdersGridScope = gridScope({
    orderType,
    userId: hasTopUpLookup ? lookupUserId : undefined,
    balanceTxnId: hasTopUpLookup ? lookupBalanceTxnId : undefined,
  });
  const myOrdersColumns: ProColumns<OrderDto>[] = [
    orderNumberColumn(),
    {
      sorter: { multiple: 97 },
      title: '状态',
      dataIndex: 'status',
      width: 124,
      render: (_, record) => (
        <Space size={4} wrap>
          {orderStatusTag(record)}
          {record.refundedAmount != null && (
            <Tooltip title={`人工退款累计 ${record.refundedAmount}`}>
              <Tag color="orange">已退款</Tag>
            </Tooltip>
          )}
        </Space>
      ),
    },
    {
      sorter: { multiple: 99 },
      title: '标题',
      dataIndex: 'subject',
      hideInTable: true,
      render: (_, order) => orderSubject(order),
    },
    {
      sorter: { multiple: 98 },
      title: '标价 (USD)',
      dataIndex: 'amount',
      hideInTable: isTopUpView,
      width: 110,
      render: (_, record) => record.amount ?? '-',
    },
    {
      sorter: { multiple: 96 },
      title: isTopUpView ? '入账金额' : '应付',
      dataIndex: 'payAmount',
      width: 140,
      render: (_, order) =>
        order.payAmount
          ? `${order.payAmount} ${currencyLabel(order.payCurrency)}`
          : '-',
    },
    {
      sorter: { multiple: 95 },
      title: isTopUpView ? '充值方式' : '支付方式',
      dataIndex: 'payChannel',
      width: 150,
      render: (_, record) => {
        const label = payChannelLabel(record);
        if (!label) return '-';
        const meta = record.payChannel
          ? PAY_CHANNEL_META[record.payChannel]
          : undefined;
        return <Tag color={meta?.color ?? 'default'}>{label}</Tag>;
      },
    },
    {
      fixed: 'right' as const,
      title: '操作',
      width: 195,
      render: (_, order) =>
        order.orderType === 'TopUp' ? (
          renderDetailsLink(order)
        ) : (
          <Space>
            {renderDetailsLink(order)}
            <Button
              size="small"
              type="primary"
              disabled={!canStartPayment || order.status !== 'PendingPayment'}
              onClick={() => {
                if (payInFlight.current) return;
                setPayTarget(order);
                setPayCredential(null);
                setPayMethod(order.payChannel ?? 'WechatNative');
              }}
            >
              支付
            </Button>
            <Button
              size="small"
              danger
              disabled={order.status !== 'PendingPayment'}
              onClick={() => doCancel(order)}
            >
              取消
            </Button>
          </Space>
        ),
    },
  ];
  const myOrdersGrid = useProQuery<OrderDto>(businessGridQueries.myOrders, {
    name: '我的订单',
    remember: true,
    columns: myOrdersColumns,
    kinds: { amount: 'decimal', payAmount: 'decimal' },
    scope: myOrdersGridScope,
  });
  const ordersGridScope = gridScope({
    orderType,
    hasAnomaly: hasAnomaly || undefined,
    userId: hasTopUpLookup ? lookupUserId : undefined,
    balanceTxnId: hasTopUpLookup ? lookupBalanceTxnId : undefined,
  });
  const ordersColumns: ProColumns<OrderDto>[] = [
    orderNumberColumn(),
    {
      sorter: { multiple: 96 },
      title: '状态',
      dataIndex: 'status',
      width: 124,
      render: (_, order) => (
        <Space size={4} wrap>
          {orderStatusTag(order)}
          {order.paymentAnomaly && <Tag color="warning">支付异常</Tag>}
        </Space>
      ),
    },
    {
      sorter: { multiple: 98 },
      title: '标题',
      dataIndex: 'subject',
      hideInTable: true,
      render: (_, order) => orderSubject(order),
    },
    userIdColumn(99),
    {
      title: isTopUpView ? '入账金额' : '标价（USD）',
      dataIndex: isTopUpView ? 'payAmount' : 'amount',
      sorter: { multiple: 94 },
      width: 125,
      render: (_, order) =>
        isTopUpView
          ? `${order.payAmount ?? '—'} ${currencyLabel(order.payCurrency)}`
          : (order.amount ?? '—'),
    },
    {
      sorter: { multiple: 97 },
      title: isTopUpView ? '充值方式' : '支付方式',
      dataIndex: 'payChannel',
      width: 150,
      render: (_, order) => payChannelLabel(order) ?? '—',
    },
    {
      sorter: { multiple: 95 },
      title: '创建时间',
      dataIndex: 'creationTime',
      width: 160,
      render: (_, order) => fmtTime(order.creationTime),
    },
    {
      fixed: 'right' as const,
      title: '操作',
      width: 72,
      render: (_, order) => renderDetailsLink(order),
    },
  ];
  const ordersGrid = useProQuery<OrderDto>(businessGridQueries.orders, {
    name: '全部订单',
    remember: true,
    columns: ordersColumns,
    kinds: {
      amount: 'decimal',
      payAmount: 'decimal',
      creationTime: 'date',
    },
    scope: ordersGridScope,
  });
  return (
    <PageContainer
      title="订单管理"
      extra={
        configurationPath && (
          <ConfigurationLink to={configurationPath}>订单规则</ConfigurationLink>
        )
      }
    >
      {hasTopUpLookup && (
        <Alert
          showIcon
          type={invalidTopUpLookup ? 'warning' : 'info'}
          title={
            invalidTopUpLookup
              ? '充值入账记录链接无效或没有查看权限'
              : `余额流水 ${lookupBalanceTxnId} 的充值入账记录`
          }
          action={
            <Link to={`${pathname}?view=${activeTab}&orderType=TopUp`}>
              查看全部充值入账记录
            </Link>
          }
          style={{ marginBottom: 12 }}
        />
      )}
      {(invalidOrderLink || detailError) && (
        <Alert
          showIcon
          type="warning"
          title={invalidOrderLink ? '订单链接无效' : detailError}
          action={
            <Button size="small" onClick={closeOrderDetail}>
              查看订单列表
            </Button>
          }
          style={{ marginBottom: 12 }}
        />
      )}
      {!acceptsOrders && (
        <Alert
          type="warning"
          showIcon
          title="订单已停止受理"
          description="可以查看已有订单并处理已发起事项。"
          style={{ marginBottom: 12 }}
        />
      )}
      {activeTab !== 'all' && personalAllowed && (
        <Card size="small" style={{ marginBottom: 12 }}>
          <Space wrap>
            <strong>当前后台账号</strong>
            <span>{currentUserId}</span>
            {headerTitle}
          </Space>
          <div>只显示该账号的订单和余额流水，不包含关联会员的资产。</div>
        </Card>
      )}
      <Tabs
        activeKey={activeTab}
        onChange={(key) => history.push(`${pathname}?view=${key}`)}
        destroyOnHidden
        items={[
          ...(access.canViewAllOrders
            ? [
                {
                  key: 'all',
                  label: '全部订单',
                  children: showAll && !invalidTopUpLookup && (
                    <>
                      <div className="admin-table-toolbar">
                        {ordersGrid.searchBox}
                        <Space wrap>
                          {orderTypeSelect}
                          {hasAnomaly && (
                            <Tag color="warning">有支付异常的订单</Tag>
                          )}
                          {!isTopUpView && (
                            <Button
                              onClick={() =>
                                history.push(
                                  `${pathname}?view=all${hasAnomaly ? '' : '&hasAnomaly=true'}`,
                                )
                              }
                            >
                              {hasAnomaly ? '查看全部' : '仅看支付异常'}
                            </Button>
                          )}
                        </Space>
                      </div>
                      <ProTable<OrderDto>
                        {...listDefaults}
                        aria-label="全部订单"
                        rowKey="id"
                        columns={ordersColumns}
                        {...ordersGrid.queryProps}
                        scroll={{ x: 991 }}
                        key={recordsKey}
                      />
                    </>
                  ),
                },
              ]
            : []),
          ...(personalAllowed
            ? [
                {
                  key: 'orders',
                  label: showAll ? '本人记录（后台账号）' : '我的订单',
                  children: !invalidTopUpLookup && (
                    <>
                      <div className="admin-table-toolbar">
                        {myOrdersGrid.searchBox}
                        <Space wrap>
                          {orderTypeSelect}
                          {!isTopUpView && (
                            <Button
                              type="primary"
                              icon={<PlusOutlined />}
                              disabled={!acceptsOrders}
                              onClick={() => setCreateOpen(true)}
                            >
                              创建订单
                            </Button>
                          )}
                        </Space>
                      </div>
                      <ProTable<OrderDto>
                        {...listDefaults}
                        aria-label="我的订单"
                        rowKey="id"
                        columns={myOrdersColumns}
                        {...myOrdersGrid.queryProps}
                        scroll={{ x: 920 }}
                        key={recordsKey}
                      />
                    </>
                  ),
                },
                ...(showAll
                  ? []
                  : [
                      {
                        key: 'txns',
                        label: '我的余额流水',
                        children: (
                          <>
                            <div className="admin-table-toolbar">
                              {myTxnsGrid.searchBox}
                              <DatePicker.RangePicker
                                showTime
                                onChange={(range) => {
                                  const next: [string | null, string | null] = [
                                    range?.[0]?.toISOString() ?? null,
                                    range?.[1]?.toISOString() ?? null,
                                  ];
                                  setTxnRange(next);
                                }}
                              />
                            </div>
                            <ProTable<BalanceTxnDto>
                              {...listDefaults}
                              aria-label="我的余额流水"
                              rowKey="id"
                              columns={txnColumns}
                              {...myTxnsGrid.queryProps}
                            />
                          </>
                        ),
                      },
                    ]),
              ]
            : []),
        ]}
      />

      <Modal
        title="创建订单"
        open={createOpen}
        okText="创建订单"
        okButtonProps={{ disabled: !acceptsOrders }}
        onOk={submitCreate}
        onCancel={() => {
          if (!createInFlight.current) setCreateOpen(false);
        }}
        confirmLoading={creating}
        closable={!creating}
        keyboard={!creating}
        mask={{ closable: !creating }}
        cancelButtonProps={{ disabled: creating }}
        destroyOnHidden
      >
        <Form
          form={form}
          layout="vertical"
          disabled={creating}
          initialValues={{ amount: '10.00' }}
        >
          <Form.Item
            name="subject"
            label="标题"
            rules={[{ required: true, message: '请输入标题' }]}
          >
            <Input placeholder="业务单标题" />
          </Form.Item>
          <Form.Item
            name="amount"
            label="标价（USD，两位小数）"
            rules={[{ required: true, message: '请输入金额' }]}
          >
            <Input placeholder="10.00" />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        title={`${payCredential ? '支付凭据' : '发起支付'} · ${payTarget?.orderNo ?? ''}`}
        open={payTarget != null}
        okText="发起支付"
        okButtonProps={{ disabled: !canStartPayment }}
        onOk={submitPay}
        onCancel={closePayment}
        confirmLoading={paying}
        closable={!paying}
        keyboard={!paying}
        mask={{ closable: !paying }}
        cancelButtonProps={{ disabled: paying }}
        footer={
          payCredential ? (
            <Space wrap>
              <Button onClick={() => setPayCredential(null)}>
                更换支付方式
              </Button>
              <Button onClick={copyPayment}>复制支付凭据</Button>
              {checkoutUrl && (
                <Button
                  type="primary"
                  href={checkoutUrl}
                  target="_blank"
                  rel="noopener noreferrer"
                >
                  打开 Stripe 支付页
                </Button>
              )}
              <Button onClick={closePayment}>关闭</Button>
            </Space>
          ) : undefined
        }
        destroyOnHidden
      >
        <Space orientation="vertical" style={{ width: '100%' }}>
          {payCredential ? (
            <Card
              size="small"
              title={
                PAY_CHANNEL_META[payCredential.method]?.label ??
                payCredential.method
              }
            >
              <div style={{ wordBreak: 'break-all' }}>
                {payCredential.value}
              </div>
            </Card>
          ) : (
            <>
              <Select
                aria-label="支付方式"
                style={{ width: '100%' }}
                value={payMethod}
                disabled={paying}
                onChange={(method) => {
                  if (!payInFlight.current) setPayMethod(method);
                }}
                options={PAY_METHOD_GROUPS.map(({ groupLabel, methods }) => ({
                  label: groupLabel,
                  options: methods,
                }))}
              />
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                第三方支付需要启用对应渠道。
              </Typography.Text>
            </>
          )}
        </Space>
      </Modal>

      <Modal
        title={`${orderDetail?.orderType === 'TopUp' ? '充值入账详情' : '订单详情'} · ${orderDetail?.orderNo ?? ''}`}
        open={orderDetail != null}
        footer={null}
        onCancel={closeOrderDetail}
        width={560}
      >
        {orderDetail && (
          <Space orientation="vertical" style={{ width: '100%' }} size={8}>
            <Space wrap>
              {orderStatusTag(orderDetail)}
              {orderDetail.paymentAnomaly && (
                <Tag color="warning">支付异常</Tag>
              )}
              {orderDetail.refundedAmount != null && (
                <Tag color="orange">退款累计 {orderDetail.refundedAmount}</Tag>
              )}
            </Space>
            <Typography.Paragraph style={{ marginBottom: 0 }}>
              {orderDetail.orderType === 'TopUp'
                ? `账户充值 · 入账 ${orderDetail.payAmount ?? '—'} ${currencyLabel(orderDetail.payCurrency)}`
                : `${orderDetail.subject} · 标价 ${orderDetail.amount ?? '—'} USD`}
            </Typography.Paragraph>
            {orderDetail.userId && (
              <UserNameWithId
                id={orderDetail.userId}
                name={orderDetail.userDisplayName}
              />
            )}
            <OrderTimeline order={orderDetail} />
            <OrderDetailFacts order={orderDetail} />
          </Space>
        )}
      </Modal>
    </PageContainer>
  );
}

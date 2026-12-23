import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { history, Link, useAccess, useLocation, useModel } from '@umijs/max';
import {
  Alert,
  Button,
  Card,
  Form,
  Input,
  Select,
  Space,
  Statistic,
  Tag,
  Tooltip,
  Typography,
} from 'antd';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { businessGridQueries, gridScope } from '@/abp/businessGrid';
import {
  BALANCE_ACTION_LABELS,
  type BalanceTxnDto,
  getMemberBalances,
  getMemberTxns,
  type MemberBalanceDto,
  type MemberBalanceGridRowDto,
  queryMemberBalanceAccounts,
} from '@/abp/collectionAdmin';
import { searchUserOptions } from '@/abp/identity';
import { currencyLabel } from '@/abp/ordering';
import { userOption } from '@/abp/userNickname';

import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import UserNameWithId from '@/components/UserNameWithId';
import { useEmployeeDirectoryRefresh } from '@/hooks/useEmployeeDirectoryRefresh';

import { uuidPattern } from '@/utils/uuid';
import {
  depositRecordUrl,
  memberFundsUrl,
  orderRecordUrl,
  withdrawalFundsUrl,
  withdrawalRecordUrl,
} from './record-links';
import { useChainRecordRefresh } from './use-chain-record-refresh';

const { Text } = Typography;

const fmtTime = (value: string) => {
  const time = new Date(value);
  return Number.isNaN(time.getTime()) ? value : time.toLocaleString();
};

export default function MemberFundsPage() {
  const access = useAccess();
  const { search } = useLocation();
  const { initialState } = useModel('@@initialState');
  const currentUser = initialState?.currentUser?.userid;
  const query = new URLSearchParams(search);
  const requestedUserId = query.get('userId');
  const requestedTxnId = query.get('txnId');
  const requestedWithdrawalId = query.get('withdrawalId');
  const hasRecordLink =
    requestedUserId !== null ||
    requestedTxnId !== null ||
    requestedWithdrawalId !== null;
  const invalidRecordLink =
    hasRecordLink &&
    (!requestedUserId ||
      !uuidPattern.test(requestedUserId) ||
      (requestedTxnId !== null && !uuidPattern.test(requestedTxnId)) ||
      (requestedWithdrawalId !== null &&
        !uuidPattern.test(requestedWithdrawalId)));
  const linkedUserId = !invalidRecordLink
    ? requestedUserId?.toLowerCase()
    : undefined;
  const txnId = !invalidRecordLink ? requestedTxnId?.toLowerCase() : undefined;
  const withdrawalId = !invalidRecordLink
    ? requestedWithdrawalId?.toLowerCase()
    : undefined;
  const userId = linkedUserId;
  const userLabels = useRef<Record<string, string>>({});
  const [userOptions, setUserOptions] = useState<
    { label: string; value: string }[]
  >([]);
  const [searching, setSearching] = useState(false);
  const [funds, setFunds] = useState<{
    userId: string;
    queryKey: string;
    userDisplayName?: string | null;
    balances: MemberBalanceDto[];
    txns: BalanceTxnDto[];
    total: number;
  }>();
  const paginationKey = `${userId ?? ''}:${withdrawalId ?? ''}`;
  const queryKey = `${paginationKey}:${txnId ?? ''}:`;
  const balances = funds?.userId === userId ? (funds?.balances ?? []) : [];
  const txns = funds?.queryKey === queryKey ? funds.txns : [];
  const [loading, setLoading] = useState(!!linkedUserId);
  const [loadFailed, setLoadFailed] = useState(false);
  const fundsRequest = useRef(0);

  const [searchError, setSearchError] = useState<string | null>(null);
  const searchTimer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const searchVersion = useRef(0);
  useEffect(
    () => () => {
      searchVersion.current++;
      if (searchTimer.current != null) {
        clearTimeout(searchTimer.current);
      }
    },
    [],
  );
  const searchUsers = useCallback(async (keyword: string, version: number) => {
    try {
      const result = await searchUserOptions(keyword.trim());
      if (version !== searchVersion.current) return;
      setUserOptions(result.items.map(userOption));
    } catch {
      if (version !== searchVersion.current) return;
      setUserOptions([]);
      setSearchError('用户搜索失败，请稍后重试。');
    } finally {
      if (version === searchVersion.current) setSearching(false);
    }
  }, []);

  const focusedTxn = txnId
    ? txns.find((item) => item.id.toLowerCase() === txnId)
    : undefined;
  const canViewRelatedOrder =
    access.canViewAllOrders ||
    (access.canViewOwnOrders &&
      currentUser &&
      userId &&
      currentUser.toLowerCase() === userId.toLowerCase());

  function renderBusiness(row: BalanceTxnDto) {
    const depositId = row.depositOrderId;
    const businessId = row.businessId;
    let label = row.businessType ?? '—';
    let id: string | undefined;
    let href: string | undefined;
    if (row.action === 'DepositCredit') {
      label = '账户充值';
      id = depositId ?? undefined;
      if (depositId && access.canViewDepositRecords)
        href = depositRecordUrl(depositId);
    } else if (row.businessType === 'Order') {
      label = '业务订单';
      id = businessId;
      if (businessId && canViewRelatedOrder) href = orderRecordUrl(businessId);
    } else if (row.businessType === 'Withdraw') {
      label = '提现单';
      id = businessId;
      if (businessId && access.canAdminWithdrawals)
        href = withdrawalRecordUrl(businessId);
    }
    if (href)
      return (
        <Link to={href} aria-label={`查看${label} ${id}`}>
          {label}
        </Link>
      );
    return id ? (
      <Text copyable={{ text: id }}>
        {label} {id}
      </Text>
    ) : (
      label
    );
  }

  const columns: ProColumns<BalanceTxnDto>[] = [
    {
      sorter: { multiple: 100 },
      title: '时间',
      dataIndex: 'creationTime',
      width: 150,
      render: (_, row) => fmtTime(row.creationTime),
    },
    {
      sorter: { multiple: 101 },
      title: '动作',
      dataIndex: 'action',
      width: 110,
      render: (_, row) => {
        const cfg = BALANCE_ACTION_LABELS[row.action] ?? {
          color: 'default',
          text: row.action,
        };
        return <Tag color={cfg.color}>{cfg.text}</Tag>;
      },
    },
    {
      sorter: { multiple: 99 },
      title: '币种',
      dataIndex: 'currency',
      width: 80,
      render: (_, row) => <Tag color="cyan">{currencyLabel(row.currency)}</Tag>,
    },
    {
      sorter: { multiple: 98 },
      title: '金额',
      dataIndex: 'amount',
      width: 130,
      align: 'right' as const,
      render: (_, row) => (
        <Text type={row.amount.startsWith('-') ? 'danger' : undefined}>
          {row.amount}
        </Text>
      ),
    },
    {
      sorter: { multiple: 97 },
      title: '变动后余额',
      dataIndex: 'balanceAfter',
      width: 130,
      align: 'right' as const,
    },
    {
      sorter: { multiple: 96 },
      title: '业务',
      dataIndex: 'businessType',
      width: 180,
      ellipsis: true,
      render: (_, row) => renderBusiness(row),
    },
    {
      sorter: { multiple: 95 },
      title: '链上凭证',
      dataIndex: 'txHash',
      width: 160,
      ellipsis: true,
      render: (_, row) =>
        row.txHash ? (
          <Text
            copyable={{ text: row.txHash }}
            style={{ fontFamily: 'monospace', fontSize: 11 }}
          >{`${row.txHash.slice(0, 12)}...${row.txHash.slice(-6)}`}</Text>
        ) : (
          '-'
        ),
    },
    {
      sorter: { multiple: 94 },
      title: '流水号',
      dataIndex: 'id',
      width: 130,
      render: (_, row) =>
        userId && !txnId ? (
          <Link
            to={
              withdrawalId
                ? withdrawalFundsUrl(userId, withdrawalId, row.id)
                : memberFundsUrl(userId, row.id)
            }
            aria-label={`查看余额流水 ${row.id}`}
          >
            {row.id.slice(0, 8)}…
          </Link>
        ) : (
          <Tooltip title={row.id}>
            <Text>{row.id.slice(0, 8)}…</Text>
          </Tooltip>
        ),
    },
  ];

  const displayName =
    access.canManageUsers && funds?.userId === userId
      ? funds?.userDisplayName
      : null;
  const userLabel =
    (userId && userLabels.current[userId]) || displayName || linkedUserId;
  const options =
    userId &&
    userLabel &&
    !userOptions.some((option) => option.value === userId)
      ? [{ label: userLabel, value: userId }, ...userOptions]
      : userOptions;

  function openUser(nextId?: string, label?: string) {
    if (!nextId) {
      if (userId) history.push('/collection/member-funds');
      return;
    }
    const normalized = nextId.trim().toLowerCase();
    if (label) userLabels.current[normalized] = label;
    if (userId === normalized && !txnId && !withdrawalId) return;
    fundsRequest.current += 1;
    setFunds(undefined);
    setLoadFailed(false);
    setLoading(true);

    const url = memberFundsUrl(normalized);
    if (userId) history.replace(url);
    else history.push(url);
  }

  const memberTxnsGridScope = gridScope({ userId, txnId, withdrawalId });

  const memberTxnsGrid = useProQuery<BalanceTxnDto>(
    businessGridQueries.memberTxns,
    {
      scope: memberTxnsGridScope,
      name: '用户余额流水',
      remember: true,
      columns,
      kinds: {
        amount: 'decimal',
        balanceAfter: 'decimal',
        creationTime: 'date',
      },

      enabled: !!userId && !txnId && !invalidRecordLink,
    },
  );

  const { refresh } = memberTxnsGrid;
  const reloadFunds = useCallback(
    async (background = false) => {
      if (!userId) return;
      const request = ++fundsRequest.current;
      if (!background) setLoading(true);
      try {
        const [balanceResult, txnResult] = await Promise.all([
          getMemberBalances(userId),
          txnId
            ? getMemberTxns({
                userId,
                skipCount: 0,
                maxResultCount: 1,
                ...(txnId ? { txnId } : {}),
                ...(withdrawalId ? { withdrawalId } : {}),
              })
            : Promise.resolve({ items: [], totalCount: 0 }),
          background && !txnId ? refresh() : undefined,
        ]);
        if (request !== fundsRequest.current) return;
        setFunds({
          userId,
          queryKey,
          userDisplayName: balanceResult.userDisplayName,
          balances: balanceResult.items ?? [],
          txns: txnResult.items ?? [],
          total: txnResult.totalCount ?? 0,
        });
        setLoadFailed(false);
      } catch {
        if (!background && request === fundsRequest.current)
          setLoadFailed(true);
      } finally {
        if (request === fundsRequest.current) setLoading(false);
      }
    },
    [refresh, userId, queryKey, txnId, withdrawalId],
  );
  useEffect(() => {
    void reloadFunds();
    return () => {
      fundsRequest.current++;
    };
  }, [reloadFunds]);
  useChainRecordRefresh(reloadFunds);

  return (
    <PageContainer
      title="用户余额"
      content="余额和流水按后台用户 ID 查询。关联会员仍使用独立账号。"
    >
      <Space orientation="vertical" style={{ width: '100%' }} size={16}>
        {invalidRecordLink && (
          <Alert
            type="warning"
            showIcon
            title="余额流水链接无效"
            action={<Link to="/collection/member-funds">返回用户余额</Link>}
          />
        )}
        {userId && <Link to="/collection/member-funds">返回用户余额</Link>}
        <Card title="选择后台用户" size="small">
          {searchError && (
            <Alert
              type="error"
              showIcon
              style={{ marginBottom: 8 }}
              title={searchError}
            />
          )}
          {access.canManageUsers ? (
            <Select
              aria-label="按昵称或登录名搜索用户"
              placeholder="按昵称或登录名搜索（至少 2 个字符）"
              style={{ width: '100%', maxWidth: 420 }}
              loading={searching}
              value={userId}
              showSearch={{
                filterOption: false,
                onSearch: (keyword) => {
                  const version = ++searchVersion.current;
                  if (searchTimer.current != null) {
                    clearTimeout(searchTimer.current);
                  }
                  setSearchError(null);
                  setUserOptions([]);
                  setSearching(keyword.trim().length >= 2);
                  if (keyword.trim().length < 2) return;
                  searchTimer.current = setTimeout(() => {
                    searchTimer.current = null;
                    void searchUsers(keyword, version);
                  }, 300);
                },
              }}
              onChange={(value, option) => {
                const label =
                  !Array.isArray(option) && typeof option?.label === 'string'
                    ? option.label
                    : undefined;
                openUser(value, label);
              }}
              options={options}
              allowClear
              popupMatchSelectWidth={false}
            />
          ) : (
            <Form<{ userId: string }>
              key={linkedUserId ?? 'manual'}
              initialValues={{ userId: linkedUserId }}
              layout="vertical"
              onFinish={({ userId: value }) => openUser(value.trim())}
              scrollToFirstError={{ focus: true }}
              style={{ maxWidth: 420 }}
            >
              <Form.Item
                name="userId"
                label="用户 ID"
                normalize={(value: string) => value.trim()}
                rules={[
                  { required: true, message: '请输入用户 ID' },
                  {
                    pattern: uuidPattern,
                    message: '请输入带连字符的完整用户 ID',
                  },
                ]}
                validateTrigger="onBlur"
                extra="输入带连字符的完整用户 ID。没有余额记录的用户也可以查询。"
              >
                <Input
                  autoCapitalize="none"
                  autoCorrect="off"
                  spellCheck={false}
                />
              </Form.Item>
              <Button type="primary" htmlType="submit">
                查询余额与流水
              </Button>
            </Form>
          )}
        </Card>

        {userId ? (
          <>
            {loadFailed && (
              <Alert
                type="error"
                showIcon
                title="加载余额和流水失败"
                action={
                  <Button onClick={() => void reloadFunds()}>重试</Button>
                }
              />
            )}
            <Card
              title={
                <Space wrap>
                  余额 <UserNameWithId id={userId} name={displayName} />
                </Space>
              }
              extra={
                access.canCreateBalanceAdjustments &&
                funds?.userId === userId &&
                !loading &&
                !invalidRecordLink && (
                  <Link
                    to={`/finance/balance-adjustments?createFor=${encodeURIComponent(userId)}`}
                  >
                    申请余额调整
                  </Link>
                )
              }
              size="small"
              loading={loading}
            >
              {!balances.length && (
                <Text type="secondary">该后台用户暂无余额记录</Text>
              )}
              <Space size={36} wrap>
                {balances.map((b) => (
                  <Space key={b.currency} orientation="vertical" size={0}>
                    <Tag color="cyan">{currencyLabel(b.currency)}</Tag>
                    <Space size={24} wrap>
                      <Statistic
                        title="可用"
                        value={b.balance}
                        formatter={() => b.balance}
                        styles={{ content: { fontSize: 18 } }}
                      />
                      <Statistic
                        title="冻结"
                        value={b.frozen}
                        formatter={() => b.frozen}
                        styles={{ content: { fontSize: 18 } }}
                      />
                      <Statistic
                        title="合计"
                        value={b.total}
                        formatter={() => b.total}
                        styles={{ content: { fontSize: 18 } }}
                      />
                    </Space>
                  </Space>
                ))}
              </Space>
            </Card>
            <Card title={withdrawalId ? '提现关联流水' : '余额流水'}>
              {withdrawalId && (
                <Alert
                  type="info"
                  title={
                    <Text copyable={{ text: withdrawalId }}>
                      提现单号 {withdrawalId}
                    </Text>
                  }
                  action={
                    <Link to={memberFundsUrl(userId)}>查看该用户全部流水</Link>
                  }
                  style={{ marginBottom: 12 }}
                />
              )}
              {txnId && (
                <Alert
                  type={focusedTxn || loading ? 'info' : 'warning'}
                  showIcon
                  title={
                    focusedTxn
                      ? `已定位余额流水 ${txnId}`
                      : loading
                        ? '正在定位余额流水'
                        : loadFailed
                          ? '暂无法定位该流水'
                          : '未找到该余额流水'
                  }
                  action={
                    withdrawalId ? (
                      <Link to={withdrawalFundsUrl(userId, withdrawalId)}>
                        查看该提现的全部流水
                      </Link>
                    ) : (
                      <Link to={memberFundsUrl(userId)}>
                        查看该用户全部流水
                      </Link>
                    )
                  }
                  style={{ marginBottom: 12 }}
                />
              )}
              <div className="admin-table-toolbar">
                {!txnId && memberTxnsGrid.searchBox}
              </div>
              <ProTable<BalanceTxnDto>
                {...listDefaults}
                aria-label="用户余额流水"
                rowKey="id"
                columns={columns}
                key={txnId ?? userId}
                {...(txnId
                  ? {
                      dataSource: focusedTxn ? [focusedTxn] : [],
                      pagination: false as const,
                    }
                  : memberTxnsGrid.queryProps)}
              />
            </Card>
          </>
        ) : (
          <MemberBalanceAccounts
            canManageUsers={access.canManageUsers}
            canAdjust={access.canCreateBalanceAdjustments}
          />
        )}
      </Space>
    </PageContainer>
  );
}

function MemberBalanceAccounts({
  canManageUsers,
  canAdjust,
}: {
  canManageUsers: boolean;
  canAdjust: boolean;
}) {
  const columns = useMemo<ProColumns<MemberBalanceGridRowDto>[]>(
    () => [
      {
        dataIndex: 'userId',
        sorter: { multiple: 99 },
        title: '用户',
        formItemProps: { label: '用户 ID' },
        tooltip: '按用户 ID 筛选和排序，关键词可以输入部分 ID。',
        width: 210,
        render: (_, data) =>
          data && (
            <Space orientation="vertical" size={0}>
              <UserNameWithId
                id={data.userId}
                name={
                  canManageUsers ? data.userDisplayName || data.userName : null
                }
              />
              {canManageUsers && data.email && (
                <Text
                  type="secondary"
                  ellipsis
                  title={data.email}
                  style={{ maxWidth: 190 }}
                >
                  {data.email}
                </Text>
              )}
            </Space>
          ),
      },
      {
        dataIndex: 'usdtBalance',
        sorter: { multiple: 98 },
        title: 'USDT 可用',
        width: 145,
        align: 'right',
      },
      {
        dataIndex: 'usdtFrozen',
        sorter: { multiple: 97 },
        title: 'USDT 冻结',
        width: 145,
        align: 'right',
      },
      {
        dataIndex: 'usdcBalance',
        sorter: { multiple: 96 },
        title: 'USDC 可用',
        width: 145,
        align: 'right',
      },
      {
        dataIndex: 'usdcFrozen',
        sorter: { multiple: 95 },
        title: 'USDC 冻结',
        width: 145,
        align: 'right',
      },
      {
        dataIndex: 'updatedAt',
        sorter: { multiple: 94 },
        title: '最近更新（UTC）',
        width: 190,
        renderText: (value) =>
          value ? String(value).replace('T', ' ').slice(0, 19) : '',
      },
      {
        key: 'actions',
        fixed: 'right',
        valueType: 'option',
        title: '操作',
        width: 150,
        render: (_, data) =>
          data && (
            <Space>
              <Link to={memberFundsUrl(data.userId)}>流水</Link>
              {canAdjust && (
                <Link
                  to={`/finance/balance-adjustments?createFor=${encodeURIComponent(data.userId)}`}
                >
                  申请调整
                </Link>
              )}
            </Space>
          ),
      },
    ],
    [canAdjust, canManageUsers],
  );

  const list = useProQuery(queryMemberBalanceAccounts, {
    name: '用户资金账户',
    remember: true,
    columns,
    kinds: {
      userId: 'uuid',
      usdtBalance: 'decimal',
      usdtFrozen: 'decimal',
      usdcBalance: 'decimal',
      usdcFrozen: 'decimal',
      updatedAt: 'date',
    },
    search: { label: '搜索余额账户', placeholder: '输入关键词搜索余额账户' },
  });
  useEmployeeDirectoryRefresh(canManageUsers ? list.refresh : undefined);
  return (
    <Space orientation="vertical" size={8} style={{ width: '100%' }}>
      {list.searchBox}
      <ProTable<MemberBalanceGridRowDto>
        {...listDefaults}
        aria-label="用户资金账户"
        columns={columns}
        {...list.queryProps}
        rowKey="userId"
        scroll={{ x: 1130 }}
      />
    </Space>
  );
}

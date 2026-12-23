import {
  PageContainer,
  ProCard,
  StatisticCard,
} from '@ant-design/pro-components';
import { Link, useAccess } from '@umijs/max';
import { Alert, Card, Space, Spin, Table, Typography } from 'antd';
import { useCallback, useEffect, useState } from 'react';
import {
  getTreasuryDashboard,
  type StatusBucketDto,
  type TreasuryDashboardDto,
} from '@/abp/collectionAdmin';
import { localSorter } from '@/components/table/localValues';

import { formatForDisplay } from '@/utils/time';
import AnkrBalanceCard from './AnkrBalanceCard';
import VaultReconciliationTag from './VaultReconciliationTag';

const { Text } = Typography;

export default function CollectionDashboardPage({
  embedded = false,
}: {
  embedded?: boolean;
} = {}) {
  const access = useAccess();
  const [data, setData] = useState<TreasuryDashboardDto>();
  const [_loading, setLoading] = useState(false);
  const [loadError, setLoadError] = useState(false);

  const reload = useCallback(async () => {
    setLoading(true);
    try {
      setData(await getTreasuryDashboard());
      setLoadError(false);
    } catch {
      setLoadError(true);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    reload();
    const onVisible = () => {
      if (!document.hidden) {
        reload();
      }
    };
    const timer = setInterval(onVisible, 30_000);
    document.addEventListener('visibilitychange', onVisible);
    return () => {
      clearInterval(timer);
      document.removeEventListener('visibilitychange', onVisible);
    };
  }, [reload]);

  const statusColumn = {
    sorter: localSorter('status'),
    title: '状态',
    dataIndex: 'status',
    width: 140,
  };
  const totalColumns = [
    {
      sorter: localSorter('count', 'number'),
      title: '单数',
      dataIndex: 'count',
      width: 80,
      align: 'right' as const,
    },
    {
      sorter: localSorter('total', 'decimal'),
      title: '金额合计',
      dataIndex: 'total',
      width: 140,
      align: 'right' as const,
    },
  ];
  const statusColumns = [statusColumn, ...totalColumns];
  const withdrawColumns = [
    statusColumn,
    {
      sorter: localSorter('currency'),
      title: '币种',
      dataIndex: 'currency',
      width: 90,
    },
    ...totalColumns,
  ];

  const content = (
    <Space orientation="vertical" style={{ width: '100%' }} size={16}>
      <Alert
        type="info"
        showIcon
        title="充提统计每 30 秒自动刷新，今日数据按 UTC 日期统计。"
      />
      {access.canViewCollections && (
        <AnkrBalanceCard
          unconfiguredAction={
            access.canAdminNetwork &&
            access.canConfigureCollectionNetwork && (
              <Link to="/web3/operations?view=overview&settings=providers">
                前往第三方扫链
              </Link>
            )
          }
        />
      )}
      {loadError && !data && (
        <Alert
          type="error"
          showIcon
          title="链上监控数据加载失败，30 秒后自动重试。"
        />
      )}
      {!data ? (
        <Card loading={!loadError}>{loadError ? null : <Spin />}</Card>
      ) : (
        <>
          <StatisticCard.Group direction="row">
            <StatisticCard
              statistic={{
                title: `今日充值（${data.depositTodayCount} 笔）`,
                value: data.depositTodayAmount,
              }}
            />
            <StatisticCard.Divider />
            <StatisticCard
              statistic={{
                title: `今日提现（${data.withdrawTodayCount} 笔）`,
                value: data.withdrawTodayAmount,
              }}
            />
            <StatisticCard.Divider />
            <StatisticCard
              statistic={{
                title: '在途提现净额',
                value:
                  data.withdrawInFlight && data.withdrawInFlight.length > 1
                    ? data.withdrawInFlight
                        .map((row) => `${row.currency} ${row.amount}`)
                        .join(' / ')
                    : data.withdrawInFlightAmount,
                description: '审核后未打款且未退款，含广播失败',
              }}
            />
            <StatisticCard.Divider />
            <StatisticCard
              statistic={{
                title: '大额门持有',
                value: data.heldDepositTotal,
                description: `${data.heldDepositCount} 笔等放行`,
              }}
            />
          </StatisticCard.Group>

          <ProCard title="手续费收入与用户负债" gutter={16} wrap>
            <ProCard colSpan={{ xs: 24, md: 6 }}>
              <StatisticCard
                statistic={{
                  title: '充值手续费累计',
                  value: data.depositFeeTotal,
                  description: '已入账（Swept）单合计',
                }}
              />
            </ProCard>
            <ProCard colSpan={{ xs: 24, md: 6 }}>
              <StatisticCard
                statistic={{
                  title: '提现手续费累计',
                  value: data.withdrawFeeTotal,
                  description: '已完成（Completed）单合计',
                }}
              />
            </ProCard>
            {data.userBalances.map((b) => (
              <ProCard key={b.currency} colSpan={{ xs: 24, md: 6 }}>
                <StatisticCard
                  statistic={{
                    title: `用户 ${b.currency} 可用余额`,
                    value: b.balance,
                    formatter: () => b.balance,
                    description: `冻结 ${b.frozen}`,
                  }}
                />
              </ProCard>
            ))}
          </ProCard>

          <ProCard title="储备余额核对" gutter={16} wrap>
            {data.vaultChecks.length === 0 ? (
              <Text type="secondary">暂无每日核对记录</Text>
            ) : (
              data.vaultChecks.map((v) => {
                return (
                  <ProCard key={v.symbol} colSpan={{ xs: 24, md: 8 }}>
                    <StatisticCard
                      statistic={{
                        title: `${v.symbol} 核对后差额`,
                        value: v.reconciledDifference ?? '—',
                        formatter: () => v.reconciledDifference ?? '—',
                        description: (
                          <Space size={8} wrap>
                            <span>储备 {v.vaultBalance}</span>
                            <span>用户余额 {v.userTotal}</span>
                            <span>原始差额 {v.difference}</span>
                            <VaultReconciliationTag
                              status={v.reconciliationStatus}
                            />
                            {v.referenceBlock != null && (
                              <span>参考区块 {v.referenceBlock}</span>
                            )}
                            {v.referenceVaultAddress && (
                              <span style={{ overflowWrap: 'anywhere' }}>
                                核对金库 {v.referenceVaultAddress}
                              </span>
                            )}
                            <span>
                              最近核对 {formatForDisplay(v.checkedAt)}
                            </span>
                          </Space>
                        ),
                      }}
                    />
                  </ProCard>
                );
              })
            )}
          </ProCard>

          <ProCard gutter={16} wrap>
            <ProCard
              colSpan={{ xs: 24, md: 12 }}
              title="充值单按状态"
              headerBordered
            >
              <Table<StatusBucketDto>
                size="middle"
                scroll={{ x: 'max-content' }}
                aria-label="充值状态统计"
                rowKey={(data) => String(data.status)}
                columns={statusColumns}
                dataSource={data?.depositByStatus}
                pagination={false}
              />
            </ProCard>
            <ProCard
              colSpan={{ xs: 24, md: 12 }}
              title="提现单按状态"
              headerBordered
            >
              <Table<StatusBucketDto>
                size="middle"
                scroll={{ x: 'max-content' }}
                aria-label="提现状态统计"
                rowKey={(data) => `${data.status}|${data.currency ?? ''}`}
                columns={withdrawColumns}
                dataSource={data?.withdrawByStatus}
                pagination={false}
              />
            </ProCard>
          </ProCard>

          <Text type="secondary">
            生成于 {formatForDisplay(data.generatedAt)}（数据为 DB 聚合快照）
          </Text>
        </>
      )}
    </Space>
  );
  if (embedded) return content;
  return (
    <PageContainer
      title="链上监控"
      extra={
        <Space wrap>
          {access.canViewCollections && (
            <Link to="/collection/vault">储备余额核对</Link>
          )}
          {access.canAdminWithdrawals && (
            <Link to="/collection/hot-wallet">提现钱包监控</Link>
          )}
        </Space>
      }
    >
      {content}
    </PageContainer>
  );
}

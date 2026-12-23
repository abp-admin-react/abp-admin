import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  Card,
  Drawer,
  Input,
  InputNumber,
  Popconfirm,
  Space,
  Tag,
  Typography,
} from 'antd';
import type React from 'react';
import { useEffect, useRef, useState } from 'react';
import {
  type CacheKeyDto,
  type CacheMonitorInfoDto,
  deleteCacheKey,
  getCacheMonitorInfo,
  getCacheValue,
  queryCacheKeys,
  refreshCacheKey,
  updateCacheValue,
} from '@/abp/proModules';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { formatBytes } from '@/utils/format';

const formatTtl = (ttlSeconds?: number | null): string => {
  if (ttlSeconds == null) {
    return '永不过期';
  }
  if (ttlSeconds < 60) {
    return `${ttlSeconds} 秒`;
  }
  if (ttlSeconds < 3600) {
    return `${Math.floor(ttlSeconds / 60)} 分钟`;
  }
  if (ttlSeconds < 86400) {
    return `${Math.floor(ttlSeconds / 3600)} 小时`;
  }
  return `${Math.floor(ttlSeconds / 86400)} 天`;
};

const CacheMonitorPage: React.FC = () => {
  const access = useAccess();
  const { message } = App.useApp();
  const [info, setInfo] = useState<CacheMonitorInfoDto>();
  const [scanning, setScanning] = useState(true);
  const redisEnabled = info?.backend === 'redis' && !info.connectionError;
  const [prefixInput, setPrefixInput] = useState<string>();
  const [activePrefix, setActivePrefix] = useState<string>();
  const [valueTarget, setValueTarget] = useState<CacheKeyDto>();
  const [valueResult, setValueResult] =
    useState<Awaited<ReturnType<typeof getCacheValue>>>();
  const [valueError, setValueError] = useState<string>();
  const [valueLoading, setValueLoading] = useState(false);
  const [editValue, setEditValue] = useState<string>();
  const [editAbsSeconds, setEditAbsSeconds] = useState<number>();
  const [editSldSeconds, setEditSldSeconds] = useState<number>();
  const [saving, setSaving] = useState(false);

  const scan = async (prefix?: string) => {
    setScanning(true);
    try {
      const result = await getCacheMonitorInfo();
      setInfo(result);
      const next = prefix ?? (result.keyPrefix || 'c:');
      setPrefixInput(next);
      if (result.backend !== 'redis' || result.connectionError) return;
      if (redisEnabled && next === activePrefix)
        void grid.queryProps.actionRef.current?.reload(true);
      else setActivePrefix(next);
    } catch {
      setInfo(undefined);
    } finally {
      setScanning(false);
    }
  };
  useEffect(() => {
    void scan();
  }, []);

  const valueRequest = useRef(0);
  const closeValue = () => {
    if (saving) return;
    valueRequest.current++;
    setValueTarget(undefined);
    setValueResult(undefined);
    setEditValue(undefined);
  };
  const openValue = async (record: CacheKeyDto) => {
    const request = ++valueRequest.current;
    setValueTarget(record);
    setValueLoading(true);
    setValueResult(undefined);
    setValueError(undefined);
    setEditValue(undefined);
    setEditAbsSeconds(undefined);
    setEditSldSeconds(undefined);
    try {
      const result = await getCacheValue(record.key);
      if (request !== valueRequest.current) return;
      setValueResult(result);
      setEditValue(
        result.dataField ??
          (result.type === 'string' && !result.truncated
            ? result.content
            : undefined),
      );
    } catch (e) {
      if (request !== valueRequest.current) return;
      setValueError(
        `读取失败：${e instanceof Error ? e.message : '未知错误'}（仅允许 ABP 缓存键：c: / t: 结构前缀开头${
          info?.keyPrefix ? `；本应用键含 ${info.keyPrefix} 隔离前缀` : ''
        }）`,
      );
    } finally {
      if (request === valueRequest.current) setValueLoading(false);
    }
  };

  const saveValue = async () => {
    if (
      !access.canManageCache ||
      saving ||
      !valueTarget ||
      editValue === undefined
    ) {
      return;
    }
    setSaving(true);
    try {
      await updateCacheValue({
        key: valueTarget.key,
        value: editValue,
        absoluteExpirationSeconds: editAbsSeconds,
        slidingExpirationSeconds: editSldSeconds,
      });
      message.success('已写入');
      await openValue(valueTarget);
      grid.refresh();
    } catch (e) {
      message.error(`写值失败：${e instanceof Error ? e.message : '未知错误'}`);
    } finally {
      setSaving(false);
    }
  };

  const applyRefresh = async () => {
    if (!access.canManageCache || saving || !valueTarget) {
      return;
    }
    setSaving(true);
    try {
      await refreshCacheKey({
        key: valueTarget.key,
        absoluteExpirationSeconds: editAbsSeconds,
        slidingExpirationSeconds: editSldSeconds,
      });
      message.success('已改期');
      await openValue(valueTarget);
      grid.refresh();
    } catch (e) {
      message.error(`改期失败：${e instanceof Error ? e.message : '未知错误'}`);
    } finally {
      setSaving(false);
    }
  };

  const redisDisabled = info && info.backend !== 'redis';

  const columns: ProColumns<CacheKeyDto>[] = [
    {
      sorter: true,
      title: '键',
      dataIndex: 'key',
      ellipsis: true,
      render: (_, row) => (
        <Typography.Text title={row.key} code copyable={{ text: row.key }}>
          {row.key.length > 28
            ? `${row.key.slice(0, 12)}…${row.key.slice(-14)}`
            : row.key}
        </Typography.Text>
      ),
    },
    {
      sorter: true,
      title: '类型',
      dataIndex: 'type',
      width: 90,
      render: (_, row) => <Tag>{row.type}</Tag>,
    },
    {
      sorter: true,
      title: '过期',
      dataIndex: 'ttlSeconds',
      width: 110,
      render: (_, row) => formatTtl(row.ttlSeconds),
    },
    {
      sorter: true,
      title: '大小',
      dataIndex: 'sizeBytes',
      width: 110,
      render: (_, row) => formatBytes(row.sizeBytes),
    },
    {
      fixed: 'right' as const,
      title: '操作',
      key: 'actions',
      width: 75,
      valueType: 'option',
      render: (_, record) => (
        <Button type="link" size="small" onClick={() => openValue(record)}>
          查看
        </Button>
      ),
    },
  ];
  const grid = useProQuery<CacheKeyDto>(
    (input, signal, prefix) => queryCacheKeys(prefix ?? '', input, signal),
    {
      scope: activePrefix,
      name: '缓存键',
      search: { placeholder: '在扫描结果中搜索' },
      columns,
      kinds: { sizeBytes: 'number', ttlSeconds: 'number' },

      enabled: redisEnabled && activePrefix !== undefined,
    },
  );

  const retry = (
    <Button size="small" loading={scanning} onClick={() => scan(prefixInput)}>
      重试连接
    </Button>
  );
  return (
    <PageContainer>
      <Card title="缓存概览">
        {info ? (
          <Space size="large" wrap>
            <span>
              后端：
              {info.backend === 'redis' ? (
                <Tag color="green">Redis {info.redisVersion ?? ''}</Tag>
              ) : (
                <Tag>Memory</Tag>
              )}
            </span>
            {info.backend === 'redis' && (
              <>
                <span>总键数：{info.totalKeys ?? '-'}</span>
                <span>
                  已用内存：{formatBytes(info.usedMemoryBytes)}（上限{' '}
                  {info.maxMemoryBytes === 0
                    ? '不限制'
                    : formatBytes(info.maxMemoryBytes)}
                  ）
                </span>
              </>
            )}
            <span>
              应用隔离前缀：
              <Typography.Text code>
                {info.keyPrefix || '（未配置：键仅带 c: / t: 结构前缀）'}
              </Typography.Text>
            </span>
          </Space>
        ) : scanning ? (
          '加载中…'
        ) : (
          <Alert type="error" title="加载缓存信息失败" action={retry} />
        )}
        {info?.connectionError && (
          <Alert
            type="error"
            showIcon
            style={{ marginTop: 12 }}
            title="Redis 连接失败"
            description={info.connectionError}
            action={retry}
          />
        )}
        {info?.infoError && (
          <Alert
            type="warning"
            showIcon
            style={{ marginTop: 12 }}
            title="服务器信息不可用（连接正常，键浏览与操作不受影响）"
            description={info.infoError}
          />
        )}
        {redisDisabled && (
          <Alert
            type="info"
            showIcon
            style={{ marginTop: 12 }}
            title="当前缓存后端是 Memory（开发默认），无法枚举键。启用 Redis（Redis:IsEnabled + Redis:Configuration）后可浏览、查看与删除缓存键。"
          />
        )}
      </Card>

      {redisEnabled && (
        <Card title="键浏览" style={{ marginTop: 16 }}>
          <div className="admin-table-toolbar">
            <Input.Search
              aria-label="缓存键扫描范围"
              placeholder="键名或应用前缀，可用 c: 或 t: 限定范围"
              style={{ width: '100%', maxWidth: 380 }}
              allowClear
              enterButton="扫描"
              disabled={scanning}
              loading={scanning}
              value={prefixInput}
              onChange={(e) => setPrefixInput(e.target.value)}
              onSearch={scan}
            />
            {grid.searchBox}
          </div>
          <ProTable<CacheKeyDto>
            {...listDefaults}
            key={activePrefix}
            aria-label="缓存键"
            scroll={{ x: 700 }}
            tableLayout="fixed"
            rowKey={(data) => data.key}
            columns={columns}
            {...grid.queryProps}
          />
        </Card>
      )}

      <Drawer
        title="缓存详情"
        extra={
          access.canManageCache &&
          valueTarget && (
            <Popconfirm
              title="确认删除该缓存键？"
              description={
                <div style={{ maxWidth: 320, overflowWrap: 'anywhere' }}>
                  {valueTarget.key}
                  <br />
                  删除后依赖此键的功能可能需要重新加载数据。
                </div>
              }
              okText="确认删除"
              okButtonProps={{ danger: true }}
              cancelText="取消"
              onConfirm={async () => {
                try {
                  if (!access.canManageCache || saving) return;
                  setSaving(true);
                  await deleteCacheKey(valueTarget.key);
                  message.success('已删除');
                  closeValue();
                  grid.refresh();
                } catch {
                  message.error(
                    `删除失败（仅允许 ABP 缓存键：c: / t: 结构前缀开头${
                      info?.keyPrefix
                        ? `；本应用键含 ${info.keyPrefix} 隔离前缀`
                        : ''
                    }）`,
                  );
                } finally {
                  setSaving(false);
                }
              }}
            >
              <Button
                type="link"
                size="small"
                danger
                disabled={saving || valueLoading}
              >
                删除
              </Button>
            </Popconfirm>
          )
        }
        size={640}
        open={!!valueTarget}
        onClose={closeValue}
        destroyOnHidden
      >
        {valueTarget && (
          <Typography.Paragraph
            copyable={{ text: valueTarget.key }}
            style={{ overflowWrap: 'anywhere' }}
          >
            {valueTarget.key}
          </Typography.Paragraph>
        )}
        {valueLoading ? (
          '读取中…'
        ) : valueError ? (
          <Typography.Paragraph type="danger">
            {valueError}
          </Typography.Paragraph>
        ) : (
          <>
            <Typography.Paragraph>
              <pre style={{ whiteSpace: 'pre-wrap', wordBreak: 'break-all' }}>
                {valueResult?.content}
                {valueResult?.truncated ? '\n…（内容已截断）' : ''}
              </pre>
            </Typography.Paragraph>
            {access.canManageCache && valueTarget && (
              <details key={valueTarget.key}>
                <summary style={{ cursor: 'pointer' }}>写值 / 改期</summary>
                <Card type="inner" style={{ marginTop: 12 }}>
                  {valueTarget.type === 'hash' ||
                  valueTarget.type === 'string' ? (
                    <Space
                      orientation="vertical"
                      style={{ width: '100%' }}
                      size="small"
                    >
                      <Typography.Text type="secondary">
                        {valueTarget.type === 'hash'
                          ? '写值写入 data 字段（ABP 缓存条目为 JSON 信封，须保持可反序列化）；改期重写过期元数据，滑动过期从现在重新起算。'
                          : 'string 键写值覆盖整键原文；改期必须显式提供过期时间。'}
                      </Typography.Text>
                      <Input.TextArea
                        rows={5}
                        value={editValue}
                        onChange={(e) => setEditValue(e.target.value)}
                        placeholder={
                          valueTarget.type === 'hash'
                            ? '未能预填（非 RedisCache 条目或值超限），请粘贴完整值'
                            : '键的新内容'
                        }
                      />
                      <Space wrap>
                        <span>
                          绝对过期（秒）
                          <InputNumber
                            min={1}
                            style={{ width: 120, marginLeft: 4 }}
                            value={editAbsSeconds}
                            onChange={(v) => setEditAbsSeconds(v ?? undefined)}
                            placeholder="沿用现有"
                          />
                        </span>
                        <span>
                          滑动过期（秒）
                          <InputNumber
                            min={1}
                            style={{ width: 120, marginLeft: 4 }}
                            value={editSldSeconds}
                            onChange={(v) => setEditSldSeconds(v ?? undefined)}
                            placeholder="沿用现有"
                          />
                        </span>
                      </Space>
                      <Space>
                        <Button
                          type="primary"
                          loading={saving}
                          disabled={!editValue?.length}
                          onClick={() => void saveValue()}
                        >
                          写值
                        </Button>
                        <Button
                          loading={saving}
                          onClick={() => void applyRefresh()}
                        >
                          改期
                        </Button>
                      </Space>
                    </Space>
                  ) : (
                    <Typography.Text type="secondary">
                      该类型（{valueTarget.type}）不支持写值/改期。
                    </Typography.Text>
                  )}
                </Card>
              </details>
            )}
          </>
        )}
      </Drawer>
    </PageContainer>
  );
};

export default CacheMonitorPage;

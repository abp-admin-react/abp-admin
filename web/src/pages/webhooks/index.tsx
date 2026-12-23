import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess, useSearchParams } from '@umijs/max';
import {
  App,
  Button,
  Input,
  Modal,
  Popconfirm,
  Space,
  Switch,
  Tabs,
  Tag,
} from 'antd';
import { useState } from 'react';
import {
  createWebhookSubscription,
  deleteWebhookSendRecord,
  deleteWebhookSubscription,
  queryWebhookSendRecords,
  queryWebhookSubscriptions,
  resendWebhookSendRecord,
  updateWebhookSubscription,
  type WebhookSendRecord,
  type WebhookSubscription,
} from '@/abp/webhooks';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { isNotFound } from '@/requestErrorConfig';

function WebhooksPage({ tab, source }: { tab: string; source: string }) {
  const [, setParams] = useSearchParams();
  const access = useAccess();
  const { message } = App.useApp();

  const [subModalOpen, setSubModalOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [editingSub, setEditingSub] = useState<WebhookSubscription | null>(
    null,
  );
  const [subForm, setSubForm] = useState({
    webhookUri: '',
    secret: '',
    description: '',
    isActive: true,
    events: 'identity.user.created',
  });

  const openCreateSub = () => {
    setEditingSub(null);
    setSubForm({
      webhookUri: '',
      secret: '',
      description: '',
      isActive: true,
      events: '',
    });
    setSubModalOpen(true);
  };

  const openEditSub = (record: WebhookSubscription) => {
    setEditingSub(record);
    setSubForm({
      webhookUri: record.webhookUri,
      secret: '',
      description: record.description ?? '',
      isActive: record.isActive,
      events: record.events.join(','),
    });
    setSubModalOpen(true);
  };

  const submitSub = async () => {
    if (saving) return;
    const events = subForm.events
      .split(',')
      .map((e) => e.trim())
      .filter(Boolean);
    if (
      !subForm.webhookUri.trim() ||
      events.length === 0 ||
      (!editingSub && !subForm.secret.trim())
    ) {
      message.warning('地址、事件（逗号分隔）为必填；新建时密钥必填');
      return;
    }
    setSaving(true);
    try {
      if (editingSub) {
        await updateWebhookSubscription(editingSub.id, {
          webhookUri: subForm.webhookUri,
          secret: subForm.secret || undefined,
          description: subForm.description || undefined,
          isActive: subForm.isActive,
          events,
        });
        message.success('订阅已更新');
      } else {
        await createWebhookSubscription({
          webhookUri: subForm.webhookUri,
          secret: subForm.secret,
          description: subForm.description || undefined,
          isActive: subForm.isActive,
          events,
        });
        message.success('订阅已创建');
      }
      setSubModalOpen(false);
      subscriptions.refresh();
    } catch (error) {
      if (isNotFound(error)) {
        if (editingSub) {
          message.warning('订阅不存在或已删除，正在刷新列表');
          setSubModalOpen(false);
          subscriptions.refresh();
        } else {
          message.error('当前服务无法创建订阅');
        }
      }
    } finally {
      setSaving(false);
    }
  };

  const subscriptionColumns: ProColumns<WebhookSubscription>[] = [
    {
      sorter: true,
      title: '地址',
      dataIndex: 'webhookUri',
      ellipsis: true,
      copyable: true,
    },
    {
      sorter: true,
      title: '事件',
      dataIndex: 'events',
      ellipsis: true,
      render: (_, record) => record.events.join('、'),
    },
    {
      sorter: true,
      title: '状态',
      dataIndex: 'isActive',
      width: 80,
      render: (_, record) =>
        record.isActive ? <Tag color="green">启用</Tag> : <Tag>暂停</Tag>,
    },
    { sorter: true, title: '描述', dataIndex: 'description', ellipsis: true },
    {
      fixed: 'right' as const,
      title: '操作',
      width: access.canManageWebhookSendRecords ? 210 : 130,
      render: (_, record) => (
        <Space>
          {access.canManageWebhookSendRecords && (
            <Link to={`?tab=records&subscriptionId=${record.id}`}>
              发送记录
            </Link>
          )}
          {access.canUpdateWebhookSubscriptions ? (
            <Button
              size="small"
              type="link"
              onClick={() => openEditSub(record)}
            >
              编辑
            </Button>
          ) : null}
          {access.canDeleteWebhookSubscriptions ? (
            <Popconfirm
              title="删除订阅？"
              description="只停发不抹历史：已有发送记录保留。"
              onConfirm={async () => {
                await deleteWebhookSubscription(record.id);
                message.success('已删除');
                subscriptions.refresh();
              }}
            >
              <Button size="small" type="link" danger>
                删除
              </Button>
            </Popconfirm>
          ) : null}
        </Space>
      ),
    },
  ];

  const recordColumns: ProColumns<WebhookSendRecord>[] = [
    { sorter: true, title: '事件', dataIndex: 'eventName', width: 180 },
    {
      sorter: true,
      title: '负载',
      dataIndex: 'payload',
      ellipsis: true,
      copyable: true,
    },
    {
      sorter: true,
      title: '结果',
      dataIndex: 'succeeded',
      width: 90,
      valueEnum: { true: '成功', false: '失败' },
      render: (_, record) =>
        record.succeeded ? (
          <Tag color="green">成功</Tag>
        ) : (
          <Tag color="red">失败</Tag>
        ),
    },
    {
      sorter: true,
      title: '状态码',
      dataIndex: 'responseStatusCode',
      width: 90,
      render: (_, record) => record.responseStatusCode ?? '-',
    },
    { sorter: true, title: '尝试', dataIndex: 'attemptCount', width: 70 },
    {
      sorter: true,
      title: '最后尝试',
      dataIndex: 'lastAttemptTime',
      width: 160,
      valueType: 'dateTime',
    },
    {
      fixed: 'right' as const,
      title: '操作',
      width: access.canManageWebhooks ? 210 : 130,
      render: (_, record) => (
        <Space>
          {access.canManageWebhooks && (
            <Link to={`?subscriptionId=${record.subscriptionId}`}>
              来源订阅
            </Link>
          )}
          {access.canResendWebhookSendRecords ? (
            <Popconfirm
              title="重发此 Webhook？"
              description="以记录内负载重新入队交付作业，新结果覆盖终态。"
              onConfirm={async () => {
                await resendWebhookSendRecord(record.id);
                message.success('已重新入队');
                records.refresh();
              }}
            >
              <Button size="small" type="link">
                重发
              </Button>
            </Popconfirm>
          ) : null}
          {access.canDeleteWebhookSendRecords ? (
            <Popconfirm
              title="删除此发送记录？"
              onConfirm={async () => {
                await deleteWebhookSendRecord(record.id);
                message.success('已删除');
                records.refresh();
              }}
            >
              <Button size="small" type="link" danger>
                删除
              </Button>
            </Popconfirm>
          ) : null}
        </Space>
      ),
    },
  ];

  const records = useProQuery<WebhookSendRecord>(queryWebhookSendRecords, {
    name: '发送记录',
    remember: true,
    scope: source || undefined,
    columns: recordColumns,
    kinds: {
      succeeded: 'boolean',
      responseStatusCode: 'number',
      attemptCount: 'number',
      lastAttemptTime: 'date',
    },
  });

  const subscriptions = useProQuery<WebhookSubscription>(
    queryWebhookSubscriptions,
    {
      name: 'Webhook 订阅',
      remember: true,
      scope: source || undefined,
      columns: subscriptionColumns,
      kinds: { isActive: 'boolean' },
    },
  );

  return (
    <PageContainer title="事件回调订阅">
      {source && (
        <Space wrap style={{ marginBottom: 12 }}>
          <span>
            订阅 ID {source}
            {tab === 'subscriptions' && '（已删除的订阅只保留发送记录）'}
          </span>
          <Button
            type="link"
            onClick={() => setParams({ tab }, { replace: true })}
          >
            查看全部{tab === 'records' ? '发送记录' : '订阅'}
          </Button>
        </Space>
      )}
      <Tabs
        activeKey={tab}
        onChange={(next) =>
          setParams(
            source ? { tab: next, subscriptionId: source } : { tab: next },
          )
        }
        items={[
          ...(access.canManageWebhooks
            ? [
                {
                  key: 'subscriptions',
                  label: '订阅',
                  children: (
                    <>
                      <div className="admin-table-toolbar">
                        {subscriptions.searchBox}
                        {access.canCreateWebhookSubscriptions && (
                          <Button type="primary" onClick={openCreateSub}>
                            新建订阅
                          </Button>
                        )}
                      </div>
                      <ProTable<WebhookSubscription>
                        {...listDefaults}
                        columns={subscriptionColumns}
                        {...subscriptions.queryProps}
                        aria-label="Webhook 订阅"
                        rowKey="id"
                      />
                    </>
                  ),
                },
              ]
            : []),
          ...(access.canManageWebhookSendRecords
            ? [
                {
                  key: 'records',
                  label: '发送记录',
                  children: (
                    <>
                      <div className="admin-table-toolbar">
                        发送记录（交付终态）
                        {records.searchBox}
                      </div>
                      <ProTable<WebhookSendRecord>
                        {...listDefaults}
                        columns={recordColumns}
                        {...records.queryProps}
                        aria-label="发送记录"
                        rowKey="id"
                      />
                    </>
                  ),
                },
              ]
            : []),
        ]}
      />

      <Modal
        title={editingSub ? '编辑订阅' : '新建订阅'}
        open={subModalOpen}
        onOk={submitSub}
        confirmLoading={saving}
        cancelButtonProps={{ disabled: saving }}
        onCancel={() => {
          if (!saving) setSubModalOpen(false);
        }}
        afterClose={() => setSubForm((prior) => ({ ...prior, secret: '' }))}
        destroyOnHidden
      >
        <Space orientation="vertical" style={{ width: '100%' }} size="middle">
          <div>
            <div style={{ marginBottom: 4 }}>Webhook 地址</div>
            <Input
              aria-label="Webhook 地址"
              disabled={saving}
              value={subForm.webhookUri}
              onChange={(e) =>
                setSubForm((f) => ({ ...f, webhookUri: e.target.value }))
              }
              placeholder="https://receiver.example.com/hook"
            />
          </div>
          <div>
            <div style={{ marginBottom: 4 }}>
              {editingSub ? '密钥（留空 = 保持原值）' : 'HMAC 密钥'}
            </div>
            <Input.Password
              aria-label={editingSub ? '密钥（留空 = 保持原值）' : 'HMAC 密钥'}
              disabled={saving}
              value={subForm.secret}
              onChange={(e) =>
                setSubForm((f) => ({ ...f, secret: e.target.value }))
              }
              placeholder="至少 16 位随机字符串"
            />
          </div>
          <div>
            <div style={{ marginBottom: 4 }}>订阅事件（逗号分隔）</div>
            <Input
              aria-label="订阅事件（逗号分隔）"
              disabled={saving}
              value={subForm.events}
              onChange={(e) =>
                setSubForm((f) => ({ ...f, events: e.target.value }))
              }
              placeholder="identity.user.created, identity.user.updated"
            />
          </div>
          <div>
            <div style={{ marginBottom: 4 }}>描述</div>
            <Input
              aria-label="描述"
              disabled={saving}
              value={subForm.description}
              onChange={(e) =>
                setSubForm((f) => ({ ...f, description: e.target.value }))
              }
            />
          </div>
          <div>
            <span style={{ marginRight: 8 }}>启用</span>
            <Switch
              aria-label="启用"
              disabled={saving}
              checked={subForm.isActive}
              onChange={(checked) =>
                setSubForm((f) => ({ ...f, isActive: checked }))
              }
            />
          </div>
        </Space>
      </Modal>
    </PageContainer>
  );
}

export default function Webhooks() {
  const [params] = useSearchParams();
  const access = useAccess();
  const tab =
    !access.canManageWebhooks ||
    (access.canManageWebhookSendRecords && params.get('tab') === 'records')
      ? 'records'
      : 'subscriptions';
  const source = params.get('subscriptionId') || '';
  return <WebhooksPage key={`${tab}/${source}`} tab={tab} source={source} />;
}

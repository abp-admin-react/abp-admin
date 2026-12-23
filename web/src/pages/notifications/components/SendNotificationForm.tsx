import {
  ModalForm,
  ProFormCheckbox,
  ProFormDependency,
  type ProFormInstance,
  ProFormRadio,
  ProFormSelect,
  ProFormText,
  ProFormTextArea,
} from '@ant-design/pro-components';
import { useQuery } from '@tanstack/react-query';
import { useAccess } from '@umijs/max';
import { App, Button, Modal, Progress } from 'antd';
import React, { useState } from 'react';
import { getRoles, searchUserOptions } from '@/abp/identity';
import { getOrganizationUnits } from '@/abp/identityAdmin';
import {
  type BroadcastInput,
  broadcastNotification,
  getBroadcast,
  type NotificationSession,
  previewAudience,
  sendNotificationToUsers,
} from '@/abp/notificationManagement';
import { userOption } from '@/abp/userNickname';
import { useDictionary } from '@/hooks/useDictionary';
import { isNotFound } from '@/requestErrorConfig';
import { uuidPattern } from '@/utils/uuid';

interface Props {
  session: NotificationSession;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onSent: () => void;
}

const BROADCAST_POLL_INTERVAL_MS = 2000;

const NOTIFICATION_METHOD = {
  mailing: 'Mailing',
  sms: 'Sms',
  inApp: 'InApp',
} as const;

const SendNotificationForm: React.FC<Props> = ({
  open,
  session,
  onOpenChange,
  onSent,
}) => {
  const { message } = App.useApp();
  const [modal, dialogs] = Modal.useModal();
  const previewRequest = React.useRef<AbortController | null>(null);
  React.useEffect(() => {
    if (!open) return;
    const request = new AbortController();
    previewRequest.current = request;
    return () => request.abort();
  }, [open, session.expectedTenantId, session.expectedUserId]);
  const access = useAccess();
  const methodDict = useDictionary('NotificationMethod');
  const [batchId, setBatchId] = useState<string>();
  const form = React.useRef<ProFormInstance>(undefined);

  const {
    data: batch,
    isError,
    refetch,
  } = useQuery({
    queryKey: [
      'notification-broadcast',
      session.expectedUserId,
      session.expectedTenantId,
      batchId,
    ],
    queryFn: () => getBroadcast(batchId as string, session),
    enabled: !!batchId,
    retry: false,
    refetchInterval: (query) =>
      query.state.data?.state === 'Completed' ||
      query.state.data?.state === 'Failed' ||
      query.state.data?.state === 'Cancelled' ||
      query.state.status === 'error'
        ? false
        : BROADCAST_POLL_INTERVAL_MS,
  });

  const buildSmsProperties = (values: {
    notificationMethods?: string[];
    smsTemplateCode?: string;
    smsSignName?: string;
  }) =>
    values.notificationMethods?.includes(NOTIFICATION_METHOD.sms) &&
    values.smsTemplateCode
      ? {
          TemplateCode: values.smsTemplateCode,
          TemplateID: values.smsTemplateCode,
          ...(values.smsSignName ? { SignName: values.smsSignName } : {}),
        }
      : undefined;

  return (
    <>
      {open && dialogs}
      <ModalForm
        title="发送通知 / 公告"
        formRef={form}
        open={open}
        onOpenChange={onOpenChange}
        modalProps={{ destroyOnHidden: true }}
        width={640}
        submitter={{ searchConfig: { submitText: '核对接收范围' } }}
        onFinish={async (values) => {
          const signal = previewRequest.current?.signal;
          if (!signal || signal.aborted) return false;
          const methods: string[] = values.notificationMethods ?? [];
          const smsProperties = buildSmsProperties(values);
          const type = values.targetType;
          const selected =
            type === 'Role'
              ? values.roleId
              : type === 'OrganizationUnit'
                ? values.organizationUnitId
                : undefined;
          const targetId = selected?.value ?? selected;
          let audience: Awaited<ReturnType<typeof previewAudience>>;
          try {
            audience = await previewAudience(
              {
                targetType: type,
                targetId,
                userIds: type === 'Users' ? values.userIds : undefined,
              },
              session,
              signal,
            );
          } catch (error) {
            if (signal.aborted) return false;
            if (!isNotFound(error)) throw error;
            form.current?.setFields([
              {
                name: 'targetType',
                errors: ['接收范围暂时无法核实，请稍后重试'],
              },
            ]);
            return false;
          }
          if (signal.aborted) return false;
          if ((audience.tenantId ?? null) !== session.expectedTenantId) {
            form.current?.setFields([
              {
                name: 'targetType',
                errors: ['接收范围所属租户已变化，请重新打开页面'],
              },
            ]);
            return false;
          }
          if (!audience.count) {
            const field =
              type === 'Role'
                ? 'roleId'
                : type === 'OrganizationUnit'
                  ? 'organizationUnitId'
                  : type === 'Users'
                    ? 'userIds'
                    : 'targetType';
            form.current?.setFields([
              {
                name: field,
                errors: ['当前范围没有符合条件的后台账号，请重新选择'],
              },
            ]);
            return false;
          }
          const label = selected?.label || targetId;
          const scope =
            type === 'Role'
              ? `直接持有「${label}」的账号，不含仅从部门继承的成员`
              : type === 'OrganizationUnit'
                ? `「${label}」直属成员，不含下级部门`
                : type === 'Users'
                  ? '指定的后台账号'
                  : '全部后台账号，含未开通或已撤销准入的账号';
          const confirmed = await modal.confirm({
            title: `确认向约 ${audience.count} 个后台账号发送？`,
            content: (
              <>
                <p>
                  {audience.tenantId
                    ? `租户 ${audience.tenantName || audience.tenantId}`
                    : '宿主平台'}{' '}
                  · {scope}
                </p>
                <p>
                  渠道{' '}
                  {methods
                    .map(
                      (method) =>
                        methodDict.options.find((item) => item.value === method)
                          ?.label ?? method,
                    )
                    .join('、')}
                </p>
                <p>标题 {values.title}</p>
                <p>
                  仅统计当前后台身份，不会通知关联的会员账号。人数按当前条件估算，实际送达以发送记录为准。
                </p>
              </>
            ),
            okText: type === 'All' ? '确认全量发送' : '确认发送',
            okButtonProps: { danger: type === 'All' },
            cancelText: '返回修改',
            focusable: { autoFocusButton: 'cancel' },
          });
          if (!confirmed || signal.aborted) return false;
          if (type !== 'Users') {
            const input: BroadcastInput = {
              targetType: values.targetType,
              targetId,
              notificationMethods: methods,
              title: values.title,
              body: values.body,
              smsText: values.smsText || undefined,
              smsProperties,
            };
            const id = await broadcastNotification(input, session);
            if (signal.aborted) return false;
            message.success('已提交，正在后台发送');
            setBatchId(id);
            onOpenChange(false);
            onSent();
            return true;
          }

          await sendNotificationToUsers(
            {
              userIds: values.userIds ?? [],
              notificationMethods: methods,
              title: values.title,
              body: values.body,
              smsText: values.smsText || undefined,
              smsProperties,
              tenantId: audience.tenantId ?? undefined,
            },
            session,
          );
          if (signal.aborted) return false;
          message.success('已提交发送');
          onOpenChange(false);
          onSent();
          return true;
        }}
      >
        <ProFormRadio.Group
          name="targetType"
          label="接收范围"
          rules={[{ required: true, message: '请选择接收范围' }]}
          options={[
            { label: '指定账号', value: 'Users' },
            { label: '角色直授成员', value: 'Role' },
            { label: '部门直属成员', value: 'OrganizationUnit' },
            { label: '全部后台账号', value: 'All' },
          ]}
        />
        <ProFormDependency name={['targetType']}>
          {({ targetType }) => {
            if (targetType === 'Role') {
              return access.canManageRoles ? (
                <ProFormSelect
                  name="roleId"
                  label="目标角色"
                  showSearch
                  preserve={false}
                  fieldProps={{ labelInValue: true }}
                  rules={[{ required: true, message: '请选择角色' }]}
                  request={async ({ keyWords }) => {
                    const result = await getRoles({
                      filter: keyWords,
                      pageSize: 20,
                    });
                    return (result.items ?? []).map((r) => ({
                      label: r.name,
                      value: r.id,
                    }));
                  }}
                />
              ) : (
                <ProFormText
                  preserve={false}
                  name="roleId"
                  label="目标角色 ID"
                  rules={[
                    { required: true, message: '请输入目标角色 ID' },
                    {
                      pattern: uuidPattern,
                      message: '请输入带连字符的完整 ID',
                    },
                  ]}
                />
              );
            }
            if (targetType === 'OrganizationUnit') {
              return access.canManageOrganizationUnits ? (
                <ProFormSelect
                  name="organizationUnitId"
                  label="目标部门"
                  showSearch
                  preserve={false}
                  fieldProps={{ labelInValue: true }}
                  rules={[{ required: true, message: '请选择部门' }]}
                  request={async () => {
                    const result = await getOrganizationUnits();
                    return (result ?? []).map((o) => ({
                      label: o.displayName,
                      value: o.id,
                    }));
                  }}
                />
              ) : (
                <ProFormText
                  preserve={false}
                  name="organizationUnitId"
                  label="目标部门 ID"
                  rules={[
                    {
                      required: true,
                      message: '请输入目标部门 ID',
                    },
                    {
                      pattern: uuidPattern,
                      message: '请输入带连字符的完整 ID',
                    },
                  ]}
                />
              );
            }
            if (targetType !== 'Users') return null;
            return access.canManageUsers ? (
              <ProFormSelect
                preserve={false}
                name="userIds"
                label="接收用户"
                mode="multiple"
                showSearch
                rules={[{ required: true, message: '请选择接收用户' }]}
                request={async ({ keyWords }) => {
                  const result = await searchUserOptions(keyWords);
                  return (result.items ?? []).map(userOption);
                }}
              />
            ) : (
              <ProFormSelect
                preserve={false}
                name="userIds"
                label="接收用户 ID"
                mode="tags"
                extra="输入完整用户 ID，按回车确认。可粘贴用逗号分隔的 ID。"
                fieldProps={{ tokenSeparators: [','] }}
                rules={[
                  {
                    type: 'array',
                    min: 1,
                    required: true,
                    message: '请输入接收用户 ID',
                  },
                  {
                    type: 'array',
                    defaultField: {
                      pattern: uuidPattern,
                      message: '请输入带连字符的完整用户 ID',
                    },
                  },
                ]}
              />
            );
          }}
        </ProFormDependency>
        <ProFormDependency name={['targetType']}>
          {({ targetType }) =>
            targetType ? (
              <>
                <ProFormCheckbox.Group
                  name="notificationMethods"
                  label="渠道"
                  rules={[{ required: true, message: '至少选择一个渠道' }]}
                  options={methodDict.options}
                />
                <ProFormText
                  name="title"
                  label="标题"
                  rules={[{ required: true, message: '请输入标题' }]}
                  fieldProps={{ maxLength: 256, showCount: true }}
                />
                <ProFormTextArea
                  name="body"
                  label="正文"
                  rules={[{ required: true, message: '请输入正文' }]}
                />
                <ProFormDependency name={['notificationMethods']}>
                  {({ notificationMethods }) =>
                    notificationMethods?.includes(NOTIFICATION_METHOD.sms) ? (
                      <>
                        <ProFormText
                          name="smsTemplateCode"
                          label="短信模板编码"
                          tooltip="阿里云填模板 CODE，腾讯云填 TemplateID"
                          rules={[
                            {
                              required: true,
                              message: '渠道含短信时必填模板编码',
                            },
                          ]}
                        />
                        <ProFormText
                          name="smsSignName"
                          label="短信签名"
                          tooltip="可选。不填时用设置项里的缺省签名"
                        />
                        <ProFormTextArea
                          name="smsText"
                          label="短信模板参数"
                          tooltip='阿里云路径当模板参数 JSON（如 {"code":"123456"}）；腾讯云按位置参数'
                          placeholder='{"code":"123456"}'
                        />
                      </>
                    ) : null
                  }
                </ProFormDependency>
              </>
            ) : null
          }
        </ProFormDependency>
      </ModalForm>
      <Modal
        title="广播进度"
        open={!!batchId}
        footer={null}
        onCancel={() => setBatchId(undefined)}
      >
        {isError ? (
          <p role="alert">
            暂时无法获取发送进度，请勿重复提交。
            <Button type="link" onClick={() => refetch()}>
              重试
            </Button>
          </p>
        ) : (
          batch && (
            <>
              <p>批次 ID：{batch.id}</p>
              <p>
                状态：
                {batch.state === 'Completed'
                  ? '已完成'
                  : batch.state === 'Failed'
                    ? '失败'
                    : batch.state === 'Cancelled'
                      ? '已取消'
                      : '进行中'}
              </p>
              <Progress
                percent={
                  batch.totalCount > 0
                    ? Math.min(
                        100,
                        Math.round((batch.sentCount / batch.totalCount) * 100),
                      )
                    : batch.state === 'Completed'
                      ? 100
                      : 0
                }
                status={batch.state === 'Failed' ? 'exception' : undefined}
              />
              <p>
                已创建 {batch.sentCount}，预计 {batch.totalCount}
              </p>
            </>
          )
        )}
      </Modal>
    </>
  );
};

export default SendNotificationForm;

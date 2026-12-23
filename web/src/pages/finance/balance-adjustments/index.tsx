import {
  ModalForm,
  PageContainer,
  type ProColumns,
  ProFormSelect,
  ProFormText,
  ProFormTextArea,
  ProTable,
} from '@ant-design/pro-components';
import { history, useAccess, useLocation, useModel } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  Descriptions,
  Drawer,
  Space,
  Tabs,
  Tag,
  Typography,
} from 'antd';
import { useEffect, useState } from 'react';
import {
  approveBalanceAdjustment,
  type BalanceAdjustmentDto,
  type CreateBalanceAdjustmentInput,
  createBalanceAdjustment,
  getBalanceAdjustment,
  rejectBalanceAdjustment,
} from '@/abp/balanceAdjustments';
import { businessGridQueries, gridScope } from '@/abp/businessGrid';
import { getUser, type IdentityUserDto } from '@/abp/identity';
import { userOptionLabel } from '@/abp/userNickname';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import UserNameWithId, { userIdColumn } from '@/components/UserNameWithId';
import { queryClient } from '@/queryClient';
import { isNotFound } from '@/requestErrorConfig';
import { formatForDisplay } from '@/utils/time';
import { uuidPattern } from '@/utils/uuid';
import { voucherEntriesUrl } from '../vouchers/navigation';

const statusLabels = {
  0: { text: '待审批', color: 'processing' },
  1: { text: '已通过', color: 'success' },
  2: { text: '已拒绝', color: 'error' },
} as const;

const currencyLabels: Record<number, string> = { 3: 'USDT', 4: 'USDC' };

export function isValidAdjustmentAmount(value: string): boolean {
  if (!/^-?(?:0|[1-9]\d*)(?:\.\d{1,18})?$/.test(value) || !/[1-9]/.test(value))
    return false;
  const [whole, fraction = ''] = value.replace(/^-/, '').split('.');
  return (
    whole.length <= 10 && (whole !== '9999999999' || !/[1-9]/.test(fraction))
  );
}

function signedAmount(row: BalanceAdjustmentDto) {
  return `${row.amount.startsWith('-') ? '' : '+'}${row.amount} ${currencyLabels[row.currency] ?? row.currency}`;
}

function AdjustmentFacts({ row }: { row: BalanceAdjustmentDto }) {
  return (
    <Descriptions
      size="small"
      column={1}
      items={[
        {
          key: 'user',
          label: '调整对象',
          children: (
            <div>
              {row.userDisplayName && (
                <strong>
                  {row.userDisplayName}
                  <br />
                </strong>
              )}
              <Typography.Text copyable>{row.userId}</Typography.Text>
            </div>
          ),
        },
        {
          key: 'amount',
          label: row.amount.startsWith('-') ? '扣减可用余额' : '增加可用余额',
          children: <strong>{signedAmount(row)}</strong>,
        },
        { key: 'reason', label: '调账原因', children: row.reason },
        {
          key: 'applicant',
          label: '申请人',
          children: (
            <UserNameWithId
              id={row.applicantId}
              name={row.applicantName}
              kind="员工"
            />
          ),
        },
        {
          key: 'created',
          label: '申请时间',
          children: formatForDisplay(row.creationTime),
        },
        {
          key: 'id',
          label: '申请 ID',
          children: <Typography.Text copyable>{row.id}</Typography.Text>,
        },
      ]}
    />
  );
}

export default function BalanceAdjustmentsPage() {
  const { message } = App.useApp();
  const access = useAccess();
  const location = useLocation();
  const { initialState } = useModel('@@initialState');
  const currentUserId = initialState?.currentUser?.userid;
  const query = new URLSearchParams(location.search);
  const statusParam = query.get('status');
  const status =
    statusParam === 'all' || statusParam === '1' || statusParam === '2'
      ? statusParam
      : '0';
  const adjustmentId = query.get('adjustmentId');
  const [creating, setCreating] = useState(false);
  const [requestId, setRequestId] = useState(() => crypto.randomUUID());
  const [pendingInput, setPendingInput] =
    useState<CreateBalanceAdjustmentInput>();
  const [detail, setDetail] = useState<BalanceAdjustmentDto>();
  const [review, setReview] = useState<'approve' | 'reject'>();
  const [reviewing, setReviewing] = useState(false);
  const canReview =
    !!currentUserId &&
    detail?.status === 0 &&
    (detail.applicantId.toLowerCase() !== currentUserId.toLowerCase() ||
      access.canApproveOwnBalanceAdjustments);
  const canApprove = canReview && access.canApproveBalanceAdjustments;
  const canReject = canReview && access.canRejectBalanceAdjustments;
  const approving = review === 'approve';
  const canSubmit = approving ? canApprove : review === 'reject' && canReject;
  const [targetUser, setTargetUser] = useState<IdentityUserDto>();
  const createFor = query.get('createFor');
  const requestedUserId =
    access.canCreateBalanceAdjustments &&
    createFor &&
    uuidPattern.test(createFor)
      ? createFor
      : undefined;
  const targetUserId = pendingInput?.userId ?? requestedUserId;
  const submitText = pendingInput ? '重试原申请' : '提交申请';
  const detailVoucherId = detail?.ledgerVoucherId;

  useEffect(() => {
    if (requestedUserId) setCreating(true);
  }, [requestedUserId]);

  useEffect(() => {
    setDetail(undefined);
    setReview(undefined);
    if (!adjustmentId || !uuidPattern.test(adjustmentId)) return;
    let active = true;
    getBalanceAdjustment(adjustmentId)
      .then((result) => {
        if (active) setDetail(result);
      })
      .catch((error: unknown) => {
        if (active && isNotFound(error)) message.error('调账申请不存在');
      });
    return () => {
      active = false;
    };
  }, [adjustmentId, message]);

  useEffect(() => {
    setTargetUser(undefined);
    if (!targetUserId || !access.canManageUsers) return;
    let active = true;
    getUser(targetUserId)
      .then((user) => {
        if (active) setTargetUser(user);
      })
      .catch(() => {
      });
    return () => {
      active = false;
    };
  }, [access.canManageUsers, targetUserId]);

  function closeCreateForm() {
    setCreating(false);
    if (requestedUserId) history.replace(location.pathname);
  }

  function recordResult(result: BalanceAdjustmentDto) {
    void queryClient.invalidateQueries({ queryKey: ['workbench'] });
    setDetail(result);
    balanceAdjustmentsGrid.refresh();
  }

  const columns: ProColumns<BalanceAdjustmentDto>[] = [
    {
      sorter: { multiple: 100 },
      title: '申请 ID',
      dataIndex: 'id',
      hideInTable: true,
    },
    userIdColumn(99),
    {
      sorter: { multiple: 98 },
      title: '调整金额',
      dataIndex: 'amount',
      width: 180,
      render: (_, row) => signedAmount(row),
    },
    {
      sorter: { multiple: 97 },
      title: '状态',
      dataIndex: 'status',
      search: false,
      width: 90,
      render: (_, row) => (
        <Tag color={statusLabels[row.status].color}>
          {statusLabels[row.status].text}
        </Tag>
      ),
    },
    {
      sorter: { multiple: 96 },
      title: '原因',
      dataIndex: 'reason',
      width: 220,
      ellipsis: true,
    },
    {
      sorter: { multiple: 95 },
      title: '申请人',
      dataIndex: 'applicantId',
      formItemProps: { label: '申请人 ID' },
      tooltip: '按申请人 ID 筛选和排序',
      width: 180,
      render: (_, row) => (
        <UserNameWithId
          id={row.applicantId}
          name={row.applicantName}
          kind="员工"
        />
      ),
    },
    {
      sorter: { multiple: 94 },
      title: '申请时间',
      dataIndex: 'creationTime',
      width: 180,
      render: (_, row) => formatForDisplay(row.creationTime),
    },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      width: 72,
      render: (_, row) => (
        <Button
          type="link"
          size="small"
          onClick={() => {
            setReview(undefined);
            setDetail(row);
          }}
        >
          详情
        </Button>
      ),
    },
  ];

  const balanceAdjustmentsGridScope = gridScope({
    status: status === 'all' ? undefined : status,
  });
  const balanceAdjustmentsGrid = useProQuery<BalanceAdjustmentDto>(
    businessGridQueries.balanceAdjustments,
    {
      name: '余额调账',
      remember: true,
      columns,
      kinds: { amount: 'decimal', creationTime: 'date' },
      scope: balanceAdjustmentsGridScope,
    },
  );
  return (
    <PageContainer
      title="余额调整审批"
      content="调账对象为后台用户的可用余额。请先核对用户 ID，不可使用会员 ID。"
      extra={
        access.canCreateBalanceAdjustments ? (
          <Button type="primary" onClick={() => setCreating(true)}>
            新建调账申请
          </Button>
        ) : undefined
      }
    >
      <Tabs
        activeKey={status}
        onChange={(value) => {
          query.set('status', value);
          history.push(`${location.pathname}?${query}`);
        }}
        items={[
          { key: '0', label: '待审批' },
          { key: '1', label: '已通过' },
          { key: '2', label: '已拒绝' },
          { key: 'all', label: '全部' },
        ]}
      />
      <div className="admin-table-toolbar">
        {balanceAdjustmentsGrid.searchBox}
      </div>
      <ProTable<BalanceAdjustmentDto>
        {...listDefaults}
        aria-label="余额调账"
        rowKey="id"
        columns={columns}
        {...balanceAdjustmentsGrid.queryProps}
        scroll={{ x: 1092 }}
      />
      <ModalForm<{
        userId: string;
        currency: number;
        amount: string;
        reason: string;
      }>
        key={requestedUserId ?? 'manual'}
        title="新建调账申请"
        open={creating}
        onOpenChange={(open) => {
          if (open) setCreating(true);
          else closeCreateForm();
        }}
        modalProps={{ destroyOnHidden: true }}
        initialValues={{ currency: 3, userId: requestedUserId }}
        onInit={(_, form) => {
          if (pendingInput) form.setFieldsValue(pendingInput);
        }}
        submitter={{
          searchConfig: { submitText },
          submitButtonProps: { 'aria-label': submitText },
        }}
        onFinish={async (values) => {
          const input = pendingInput ?? {
            requestId,
            userId: requestedUserId ?? values.userId.trim(),
            currency: values.currency,
            amount: values.amount.trim(),
            reason: values.reason.trim(),
          };
          setPendingInput(input);
          try {
            await createBalanceAdjustment(input);
            void queryClient.invalidateQueries({ queryKey: ['workbench'] });
            closeCreateForm();
            setPendingInput(undefined);
            setRequestId(crypto.randomUUID());
            balanceAdjustmentsGrid.refresh();
            message.success('调账申请已提交，等待审批');
            return true;
          } catch (error) {
            if (isNotFound(error))
              message.error('未找到对应用户，请核对用户 ID');
            const responseStatus = (error as { response?: { status?: number } })
              .response?.status;
            if (responseStatus && responseStatus >= 400 && responseStatus < 500)
              setPendingInput(undefined);
            return false;
          }
        }}
      >
        {pendingInput && (
          <Alert
            type="info"
            showIcon
            title="申请结果待确认，重试将沿用原申请内容和请求号。"
          />
        )}
        {targetUser && targetUser.id === targetUserId && (
          <Typography.Paragraph>
            调整对象：{userOptionLabel(targetUser)}
          </Typography.Paragraph>
        )}
        <ProFormText
          name="userId"
          label="用户 ID"
          extra={
            targetUserId ? (
              <Typography.Text copyable={{ text: targetUserId }}>
                复制后台用户 ID
              </Typography.Text>
            ) : (
              '仅限后台用户，请勿填写会员 ID。'
            )
          }
          disabled={!!targetUserId}
          placeholder="填写后台用户 ID，或从用户余额页发起"
          rules={[
            {
              required: true,
              pattern: uuidPattern,
              message: '请输入有效的用户 ID',
            },
          ]}
        />
        <ProFormSelect
          name="currency"
          label="币种"
          disabled={!!pendingInput}
          options={[
            { label: 'USDT', value: 3 },
            { label: 'USDC', value: 4 },
          ]}
          rules={[{ required: true }]}
        />
        <ProFormText
          name="amount"
          label="调整金额"
          disabled={!!pendingInput}
          placeholder="正数增加，负数扣减"
          rules={[
            { required: true, message: '请输入调整金额' },
            {
              validator: async (_, value) => {
                if (!isValidAdjustmentAmount(String(value ?? '').trim()))
                  throw new Error(
                    '请输入非零十进制数，最多 18 位小数，绝对值不超过 9999999999',
                  );
              },
            },
          ]}
        />
        <ProFormTextArea
          name="reason"
          label="调账原因"
          disabled={!!pendingInput}
          fieldProps={{ maxLength: 512, showCount: true }}
          rules={[
            { required: true, whitespace: true, message: '请填写调账原因' },
          ]}
        />
      </ModalForm>
      {detail && canSubmit && (
        <ModalForm<{ reason: string }>
          title={approving ? '确认通过调账申请？' : '拒绝调账申请'}
          open
          width={520}
          onOpenChange={(open) => {
            if (!open && !reviewing) setReview(undefined);
          }}
          submitter={{
            searchConfig: {
              submitText: approving ? '确认通过并记账' : '确认拒绝',
            },
            resetButtonProps: { autoFocus: true },
            submitButtonProps: { danger: !approving },
          }}
          onFinish={async (values) => {
            if (!canSubmit || reviewing) return false;
            setReviewing(true);
            try {
              const result = approving
                ? await approveBalanceAdjustment(detail.id)
                : await rejectBalanceAdjustment(
                    detail.id,
                    values.reason.trim(),
                  );
              setReview(undefined);
              recordResult(result);
              message.success(
                approving ? '已审批并调整余额' : '已拒绝调账申请',
              );
              return true;
            } catch (error) {
              if (isNotFound(error))
                message.error('调账申请不存在，请刷新列表');
              balanceAdjustmentsGrid.refresh();
              return false;
            } finally {
              setReviewing(false);
            }
          }}
        >
          <AdjustmentFacts row={detail} />
          <Typography.Paragraph type={approving ? 'warning' : 'secondary'}>
            {approving
              ? '通过后立即调整上述用户的可用余额并记账。'
              : '拒绝后申请结束，用户余额保持不变。'}
          </Typography.Paragraph>
          {!approving && (
            <ProFormTextArea
              name="reason"
              label="拒绝原因"
              fieldProps={{ maxLength: 512 }}
              rules={[
                { required: true, whitespace: true, message: '请填写拒绝原因' },
              ]}
            />
          )}
        </ModalForm>
      )}
      <Drawer
        title="调账申请详情"
        footer={
          canApprove || canReject ? (
            <Space wrap style={{ display: 'flex', justifyContent: 'flex-end' }}>
              {canReject && (
                <Button
                  danger
                  disabled={reviewing}
                  onClick={() => setReview('reject')}
                >
                  拒绝
                </Button>
              )}
              {canApprove && (
                <Button
                  type="primary"
                  disabled={reviewing}
                  onClick={() => setReview('approve')}
                >
                  通过
                </Button>
              )}
            </Space>
          ) : null
        }
        size={600}
        open={!!detail}
        onClose={() => {
          if (reviewing) return;
          setReview(undefined);
          setDetail(undefined);
          if (adjustmentId) {
            query.delete('adjustmentId');
            history.replace(
              query.size ? `${location.pathname}?${query}` : location.pathname,
            );
          }
        }}
      >
        {detail && (
          <>
            <Typography.Paragraph>
              <Tag color={statusLabels[detail.status].color}>
                {statusLabels[detail.status].text}
              </Tag>
              {detail.status === 0 &&
                currentUserId &&
                !canReview &&
                (access.canApproveBalanceAdjustments ||
                  access.canRejectBalanceAdjustments) &&
                '本人申请需由其他有权限的员工审批。'}
            </Typography.Paragraph>
            <AdjustmentFacts row={detail} />
            {detail.status !== 0 && (
              <Descriptions
                column={1}
                size="small"
                items={[
                  {
                    key: 'reviewer',
                    label: '审批人',
                    children: (
                      <UserNameWithId
                        id={detail.reviewerId}
                        name={detail.reviewerName}
                        kind="员工"
                      />
                    ),
                  },
                  {
                    key: 'reviewed',
                    label: '审批时间',
                    children: detail.reviewedAt
                      ? formatForDisplay(detail.reviewedAt)
                      : '—',
                  },
                  {
                    key: 'note',
                    label: '审批意见',
                    children: detail.reviewNote ?? '—',
                  },
                  ...(detail.status === 1
                    ? [
                        {
                          key: 'txn',
                          label: '余额流水 ID',
                          children: detail.balanceTxnId ?? '—',
                        },
                        {
                          key: 'balance',
                          label: '审批后可用余额',
                          children:
                            detail.balanceAfter == null
                              ? '—'
                              : `${detail.balanceAfter} ${currencyLabels[detail.currency] ?? detail.currency}`,
                        },
                        {
                          key: 'voucher',
                          label: '记账凭证',
                          children:
                            detailVoucherId && access.canViewFinanceVouchers ? (
                              <Button
                                type="link"
                                size="small"
                                onClick={() =>
                                  history.push(voucherEntriesUrl(detailVoucherId))
                                }
                              >
                                查看分录
                              </Button>
                            ) : (
                              (detail.ledgerVoucherId ?? '—')
                            ),
                        },
                      ]
                    : []),
                ]}
              />
            )}
          </>
        )}
      </Drawer>
    </PageContainer>
  );
}

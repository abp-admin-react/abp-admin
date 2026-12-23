import {
  ModalForm,
  PageContainer,
  ProCard,
  type ProColumns,
  ProFormDigit,
  type ProFormInstance,
  ProFormSelect,
  ProFormText,
  ProFormTextArea,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess, useLocation, useModel } from '@umijs/max';
import {
  Alert,
  App,
  Button,
  Descriptions,
  Drawer,
  Popconfirm,
  Space,
  Table,
  type TableColumnsType,
  Tag,
} from 'antd';
import type React from 'react';
import { useCallback, useEffect, useRef, useState } from 'react';
import { gridScope } from '@/abp/businessGrid';
import {
  ADJUST_STATUS_LABEL,
  type AdjustStatus,
  deleteAdjust,
  FINANCE_ERROR,
  type FinManualAdjustDto,
  type FinVoucherDto,
  financeErrorCode,
  financeErrorFields,
  financeErrorText,
  financeGridQueries,
  finOwnerTypeName,
  getAdjustmentClient,
  getVoucher,
  reopenAdjust,
  resolveFinanceUserId,
  reverseAdjust,
  reverseVoucher,
  submitAdjust,
  updateAdjust,
} from '@/abp/finance';
import { financeHelpHeader } from '@/components/FinanceHelp';
import { FinanceStateView, useFinanceLoad } from '@/components/FinanceState';
import { localSorter } from '@/components/table/localValues';
import RowActions from '@/components/table/RowActions';
import { useLocalRows } from '@/components/table/useLocalRows';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import UserNameWithId from '@/components/UserNameWithId';

import { useModuleEnabled } from '@/hooks/useModuleAvailability';
import { uuidPattern } from '@/utils/uuid';
import { isNotFound } from '@/requestErrorConfig';
import { formatForDisplay } from '@/utils/time';
import {
  balanceAdjustmentUrl,
  depositRecordUrl,
  voucherBusinessTypes,
  voucherEntriesUrl,
  voucherSourceUrl,
  withdrawalRecordUrl,
} from './navigation';

type AdjustTab = 'drafts' | 'pending' | 'posted';
type TabKey = 'vouchers' | AdjustTab;

function useAdjustmentGrid(
  columns: ProColumns<FinManualAdjustDto>[],
  status: string,
) {
  return {
    columns,
    ...useProQuery<FinManualAdjustDto>(financeGridQueries.adjustments, {
      name: '账簿调账',
      remember: true,
      columns,
      kinds: { amount: 'decimal', creationTime: 'date' },
      scope: gridScope({ status }),
    }),
  };
}

const VouchersPage: React.FC = () => {
  const { message } = App.useApp();
  const access = useAccess();
  const acceptsNewWork = useModuleEnabled('Finance');
  const { initialState } = useModel('@@initialState');
  const currentUser = initialState?.currentUser as
    | { id?: string; userid?: string; userName?: string; name?: string }
    | undefined;
  const meId = resolveFinanceUserId(currentUser);
  const adjustments = getAdjustmentClient(initialState);

  const adjustFormRef = useRef<ProFormInstance>(undefined);
  const [pendingFieldErrors, setPendingFieldErrors] = useState<string[]>([]);

  const ADJUST_FORM_FIELDS = [
    'amount',
    'currency',
    'debitAccountCode',
    'debitOwnerType',
    'debitOwnerId',
    'creditAccountCode',
    'reason',
  ];
  const highlightAdjustFields = (fields: string[]) => {
    const names = fields
      .map((f) =>
        ADJUST_FORM_FIELDS.find((n) => n.toLowerCase() === f.toLowerCase()),
      )
      .filter(Boolean) as string[];
    if (!names.length) return;
    adjustFormRef.current?.setFields(
      names.map((name) => ({ name, errors: ['请检查此项'] })),
    );
    adjustFormRef.current?.scrollToField?.(names[0]);
  };
  const [tab, setTab] = useState<TabKey>('vouchers');
  const [detail, setDetail] = useState<FinVoucherDto>();
  const voucherRequest = useRef(0);
  const [createOpen, setCreateOpen] = useState(false);
  const [editingAdjust, setEditingAdjust] = useState<FinManualAdjustDto>();
  const [adjustment, setAdjustment] = useState<{
    tab: AdjustTab;
    record: FinManualAdjustDto;
  }>();
  const [rejecting, setRejecting] = useState<FinManualAdjustDto>();
  const load = useFinanceLoad();
  const canViewVouchers = !!access.canViewFinanceVouchers;
  const canCreate = !!access.canCreateFinanceAdjust;
  const canApprove = !!access.canApproveFinanceAdjust;
  const canSubmit = acceptsNewWork && !!access.canSubmitFinanceAdjust;
  const canViewDrafts = canCreate || !!access.canSubmitFinanceAdjust;
  useEffect(() => {
    if (!canCreate) {
      setEditingAdjust(undefined);
      setCreateOpen(false);
    }
  }, [canCreate]);
  const canReject = !!access.canRejectFinanceAdjust;
  const canApproveOwn = !!access.canApproveOwnFinanceAdjust;
  const mayReview = (record: FinManualAdjustDto) =>
    !!meId && (record.applicantId !== meId || canApproveOwn);
  const canRejectCurrent =
    rejecting?.status === 'Pending' && canReject && mayReview(rejecting);
  useEffect(() => {
    if (!canRejectCurrent) setRejecting(undefined);
  }, [canRejectCurrent]);
  const canReverse = !!access.canReverseFinanceAdjust;
  const canViewWithdrawal =
    access.canViewWeb3Operations && access.canAdminWithdrawals;
  const canViewDeposit =
    access.canViewWeb3Operations &&
    (access.canViewCollections || access.canAdminNetwork);

  const onActionError = (e: unknown) => {
    message.error(financeErrorText(e));
    if (financeErrorCode(e) === FINANCE_ERROR.InvalidStatus) {
      adjustGrids.drafts.refresh();
      adjustGrids.pending.refresh();
      adjustGrids.posted.refresh();
      vouchersGrid.refresh();
      setAdjustment(undefined);
    }
  };

  const openVoucher = useCallback(
    async (id: string) => {
      const request = ++voucherRequest.current;
      try {
        const result = await getVoucher(id);
        if (request === voucherRequest.current) setDetail(result);
      } catch (error) {
        if (request === voucherRequest.current) {
          message.error(
            isNotFound(error) ? '找不到该张会计凭证' : financeErrorText(error),
          );
        }
      }
    },
    [message],
  );

  useEffect(() => {
    if (!pendingFieldErrors.length || !editingAdjust) return;
    const t = setTimeout(() => {
      highlightAdjustFields(pendingFieldErrors);
      setPendingFieldErrors([]);
    }, 50);
    return () => clearTimeout(t);
  }, [pendingFieldErrors, editingAdjust]);

  const location = useLocation();
  const search = new URLSearchParams(location.search);
  const bizType = search.get('bizType');
  const recordType =
    bizType === 'deposit' || bizType === 'withdraw' ? bizType : undefined;
  const recordLabel = recordType === 'deposit' ? '充值单' : '提现单';
  const deepVoucherId = recordType ? null : search.get('voucherId');
  const bizRefId = search.get('bizRefId');
  const focusedRecordId =
    recordType && bizRefId && uuidPattern.test(bizRefId)
      ? bizRefId.toLowerCase()
      : undefined;
  const invalidRecordFilter = recordType && !focusedRecordId;
  const canViewRecord =
    recordType === 'deposit' ? canViewDeposit : canViewWithdrawal;
  useEffect(() => {
    setDetail(undefined);
    if (canViewVouchers) {
      if (deepVoucherId || recordType) setTab('vouchers');
      if (deepVoucherId) void openVoucher(deepVoucherId);
    }
    return () => {
      voucherRequest.current++;
    };
  }, [
    canViewVouchers,
    deepVoucherId,
    recordType,
    focusedRecordId,
    openVoucher,
  ]);

  const reopenDraft = async (record: FinManualAdjustDto) => {
    if (
      !acceptsNewWork ||
      !canCreate ||
      !meId ||
      record.applicantId !== meId ||
      record.status !== 'Rejected'
    )
      return;
    try {
      const draft = await reopenAdjust(record.id, { id: meId, canCreate });
      message.success('已回到草稿');
      setAdjustment(undefined);
      setEditingAdjust(draft);
      adjustGrids.drafts.refresh();
    } catch (e) {
      onActionError(e);
    }
  };

  const statusTag = (s: AdjustStatus) => {
    const cfg = ADJUST_STATUS_LABEL[s];
    return <Tag color={cfg.color}>{cfg.text}</Tag>;
  };

  const adjustColumns = (mode: AdjustTab): ProColumns<FinManualAdjustDto>[] => [
    {
      sorter: { multiple: 100 },
      title: '单号',
      dataIndex: 'adjustNo',
      width: 120,
    },
    {
      sorter: { multiple: 99 },
      title: '摘要',
      dataIndex: 'summary',
      ellipsis: true,
    },
    {
      sorter: { multiple: 98 },
      title: '金额',
      dataIndex: 'amount',
      width: 100,
      render: (_: unknown, r: FinManualAdjustDto) =>
        `${r.amount.toFixed(2)} ${r.currency}`,
    },
    {
      sorter: { multiple: 97 },
      title: '状态',
      dataIndex: 'status',
      search: false,
      width: 90,
      render: (_: unknown, r: FinManualAdjustDto) => statusTag(r.status),
    },
    {
      sorter: { multiple: 96 },
      title: '申请人',
      dataIndex: 'applicantId',
      formItemProps: { label: '申请人 ID' },
      tooltip: '按申请人 ID 筛选和排序',
      width: 160,
      render: (_, row) => (
        <UserNameWithId
          id={row.applicantId}
          name={row.applicantName}
          kind="员工"
        />
      ),
    },
    ...(mode === 'drafts'
      ? [
          {
            sorter: { multiple: 95 },
            title: '驳回意见',
            dataIndex: 'rejectReason',
            ellipsis: true,
            render: (_: unknown, r: FinManualAdjustDto) =>
              r.rejectReason ? (
                <span style={{ color: '#d46b08' }}>{r.rejectReason}</span>
              ) : (
                '-'
              ),
          },
        ]
      : []),
    {
      sorter: { multiple: 94 },
      title: '创建时间',
      dataIndex: 'creationTime',
      render: (_: unknown, r: any) => formatForDisplay(r.creationTime),
      width: 170,
    },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option' as const,
      width: 168,
      render: (_: unknown, r: FinManualAdjustDto) => {
        const acts: React.ReactNode[] = [
          <Button
            type="link"
            size="small"
            style={{ paddingInline: 0 }}
            key="detail"
            onClick={() => setAdjustment({ tab: mode, record: r })}
          >
            详情
          </Button>,
        ];
        const isApplicant = r.applicantId === meId;
        if (mode === 'drafts' && isApplicant) {
          if (r.status === 'Draft' && canCreate) {
            acts.push(
              <Button
                type="link"
                size="small"
                style={{ paddingInline: 0 }}
                key="edit"
                onClick={() => setEditingAdjust(r)}
              >
                编辑
              </Button>,
              <Popconfirm
                key="del"
                title="确认删除该草稿？"
                onConfirm={async () => {
                  try {
                    await deleteAdjust(r.id);
                    message.success('已删除');
                    adjustGrids.drafts.refresh();
                  } catch (e) {
                    onActionError(e);
                  }
                }}
              >
                <Button
                  type="link"
                  size="small"
                  style={{ paddingInline: 0 }}
                  danger
                >
                  删除
                </Button>
              </Popconfirm>,
            );
          }
          if (r.status === 'Draft' && canSubmit) {
            acts.push(
              <Popconfirm
                key="submit"
                title="提交后进入待审批，不可再改，确认？"
                onConfirm={async () => {
                  try {
                    await submitAdjust(r.id);
                    message.success('已提交审批');
                    adjustGrids.drafts.refresh();
                    adjustGrids.pending.refresh();
                  } catch (e) {
                    onActionError(e);
                    const bad = financeErrorFields(e);
                    if (bad.length && canCreate) {
                      setEditingAdjust(r);
                      setPendingFieldErrors(bad);
                    }
                  }
                }}
              >
                <Button type="link" size="small" style={{ paddingInline: 0 }}>
                  提交
                </Button>
              </Popconfirm>,
            );
          }
          if (r.status === 'Rejected' && canCreate && acceptsNewWork) {
            acts.push(
              <Popconfirm
                key="reopen"
                title="单据将回到草稿，可修改后再提交。驳回意见会保留。"
                onConfirm={() => reopenDraft(r)}
              >
                <Button type="link" size="small" style={{ paddingInline: 0 }}>
                  重新编辑
                </Button>
              </Popconfirm>,
            );
          }
        }
        if (
          mode === 'pending' &&
          r.status === 'Pending' &&
          meId &&
          !mayReview(r)
        ) {
          acts.push(
            <Tag key="self" color="orange">
              本人发起
            </Tag>,
          );
        }
        if (canReverse && r.status === 'Posted') {
          acts.push(
            <Popconfirm
              key="adj-rev"
              title="冲销这笔账簿调账，确认？"
              onConfirm={async () => {
                try {
                  await reverseAdjust(r.id);
                  message.success('已冲销');
                  adjustGrids.posted.refresh();
                  vouchersGrid.refresh();
                } catch (e) {
                  onActionError(e);
                }
              }}
            >
              <Button
                type="link"
                size="small"
                style={{ paddingInline: 0 }}
                danger
              >
                冲销
              </Button>
            </Popconfirm>,
          );
        }
        const voucherId = r.voucherId;
        if (voucherId && canViewVouchers) {
          acts.push(
            <Button
              type="link"
              size="small"
              style={{ paddingInline: 0 }}
              key="voucher"
              onClick={() => openVoucher(voucherId)}
            >
              查看会计凭证
            </Button>,
          );
        }
        return <RowActions name={r.adjustNo || r.id}>{acts}</RowActions>;
      },
    },
  ];

  const adjustmentTabs = [
    {
      key: 'drafts',
      allowed: canViewDrafts,
      label: '账簿调账草稿',
    },
    {
      key: 'pending',
      allowed: canApprove || canReject,
      label: '账簿调账待审批',
    },
    {
      key: 'posted',
      allowed: canReverse,
      label: '已过账调账',
    },
  ] as const;
  const availableTabs = [
    ...(canViewVouchers ? ['vouchers'] : []),
    ...adjustmentTabs.filter(({ allowed }) => allowed).map(({ key }) => key),
  ];

  const adjustDetail =
    adjustment && availableTabs.includes(adjustment.tab)
      ? adjustment.record
      : undefined;
  useEffect(() => {
    if (adjustment && !adjustDetail) setAdjustment(undefined);
  }, [adjustment, adjustDetail]);

  const entryColumns: TableColumnsType<
    NonNullable<FinVoucherDto['entries']>[number]
  > = [
    {
      sorter: localSorter('seq', 'number'),
      title: '#',
      dataIndex: 'seq',
      width: 50,
    },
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
      width: 120,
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
    },
    {
      sorter: localSorter('debit', 'decimal'),
      title: '借',
      dataIndex: 'debit',
      width: 90,
    },
    {
      sorter: localSorter('credit', 'decimal'),
      title: '贷',
      dataIndex: 'credit',
      width: 90,
    },
    {
      sorter: localSorter('balanceAfterText', 'decimal'),
      title: '变动后余额',
      dataIndex: 'balanceAfterText',
      width: 140,
    },
  ];
  const voucherEntries = useLocalRows<
    NonNullable<FinVoucherDto['entries']>[number]
  >(detail?.entries || [], {
    name: '凭证分录',
    keywordFields: [
      'accountCode',
      'accountName',
      'ownerId',
      'userDisplayName',
      'bucket',
    ],
    recordId: detail?.id,
  });
  const adjustLineColumns: TableColumnsType<
    FinManualAdjustDto['lines'][number]
  > = [
    {
      sorter: localSorter('accountCode'),
      title: '科目',
      dataIndex: 'accountCode',
      width: 90,
    },
    {
      sorter: localSorter('debit', 'decimal'),
      title: '借',
      dataIndex: 'debit',
      width: 90,
    },
    {
      sorter: localSorter('credit', 'decimal'),
      title: '贷',
      dataIndex: 'credit',
      width: 90,
    },
    {
      sorter: localSorter('summary'),
      title: '摘要',
      dataIndex: 'summary',
      ellipsis: true,
    },
  ];
  const adjustLines = useLocalRows(
    adjustDetail?.lines?.map((line, key) => ({ ...line, key })),
    {
      name: '调账分录',
      keywordFields: ['accountCode', 'summary'],
      recordId: adjustDetail?.id,
    },
  );
  const adjustGrids = {
    drafts: useAdjustmentGrid(adjustColumns('drafts'), 'Draft,Rejected'),
    pending: useAdjustmentGrid(adjustColumns('pending'), 'Pending'),
    posted: useAdjustmentGrid(adjustColumns('posted'), 'Posted,Reversed'),
  };
  const vouchersGridScope = gridScope({
    bizType: focusedRecordId ? recordType : undefined,
    bizRefId: focusedRecordId,
  });
  const vouchersColumns: ProColumns<FinVoucherDto>[] = [
    {
      sorter: { multiple: 100 },
      title: '凭证号',
      dataIndex: 'voucherNo',
      width: 150,
    },
    {
      sorter: { multiple: 99 },
      title: '业务类型',
      dataIndex: 'bizType',
      search: !focusedRecordId,
      width: 130,
      valueEnum: voucherBusinessTypes,
    },
    {
      sorter: { multiple: 98 },
      title: '业务单号',
      dataIndex: 'bizRefId',
      search: !focusedRecordId,
      width: 120,
    },
    {
      sorter: { multiple: 97 },
      title: '业务阶段',
      dataIndex: 'phase',
      width: 100,
    },
    {
      sorter: { multiple: 96 },
      title: '期间',
      dataIndex: 'periodLabel',
      width: 90,
    },
    {
      sorter: { multiple: 95 },
      title: '状态',
      dataIndex: 'status',
      width: 90,
      render: (_, r) => (
        <Tag color={r.status === 'Posted' ? 'success' : 'error'}>
          {r.status === 'Posted' ? '已过账' : '已冲销'}
        </Tag>
      ),
    },
    {
      sorter: { multiple: 94 },
      title: '借方合计',
      dataIndex: 'debitTotal',
      width: 100,
    },
    {
      sorter: { multiple: 93 },
      title: '贷方合计',
      dataIndex: 'creditTotal',
      width: 100,
    },
    {
      sorter: { multiple: 92 },
      title: '时间',
      dataIndex: 'creationTime',
      render: (_: unknown, r: any) => formatForDisplay(r.creationTime),
      width: 170,
    },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      width: 160,
      render: (_, r) => {
        const acts = [
          <Button
            type="link"
            size="small"
            style={{ paddingInline: 0 }}
            key="d"
            onClick={() => openVoucher(r.id)}
          >
            详情
          </Button>,
        ];
        if (
          access.canReverseFinanceVouchers &&
          r.status === 'Posted' &&
          r.bizType === 'manual-adjust' &&
          !r.reversalOf
        ) {
          acts.push(
            <Popconfirm
              key="rev"
              title="红冲将生成反向凭证，确认？"
              onConfirm={async () => {
                try {
                  await reverseVoucher(r.id);
                  message.success('已红冲');
                  vouchersGrid.refresh();
                } catch (e) {
                  message.error(financeErrorText(e));
                }
              }}
            >
              <Button
                type="link"
                size="small"
                style={{ paddingInline: 0 }}
                danger
              >
                红冲
              </Button>
            </Popconfirm>,
          );
        }
        return acts;
      },
    },
  ];
  const vouchersGrid = useProQuery<FinVoucherDto>(financeGridQueries.vouchers, {
    name: '会计凭证',
    remember: true,
    detailId: detail?.id,
    restoreDetail: (id, rows) => {
      if (
        canViewVouchers &&
        !focusedRecordId &&
        rows.some((item) => item.id === id)
      )
        void openVoucher(id);
    },
    columns: vouchersColumns,
    kinds: {
      debitTotal: 'decimal',
      creditTotal: 'decimal',
      creationTime: 'date',
    },
    scope: vouchersGridScope,
  });
  const tables = [
    {
      key: 'vouchers',
      label: '凭证列表',
      children: invalidRecordFilter ? (
        <Alert
          type="warning"
          showIcon
          title={
            recordType === 'deposit' ? '充值凭证链接无效' : '提现凭证链接无效'
          }
          action={<Link to="/finance/vouchers">查看全部凭证</Link>}
        />
      ) : (
        <>
          {focusedRecordId && (
            <Alert
              type="info"
              showIcon
              title={`${recordLabel} ${focusedRecordId} 的会计凭证`}
              style={{ marginBottom: 16 }}
              action={
                <Space wrap>
                  {canViewRecord && (
                    <Link
                      to={
                        recordType === 'deposit'
                          ? depositRecordUrl(focusedRecordId)
                          : withdrawalRecordUrl(focusedRecordId)
                      }
                    >
                      返回{recordLabel}
                    </Link>
                  )}
                  <Link to="/finance/vouchers">查看全部凭证</Link>
                </Space>
              }
            />
          )}
          <div className="admin-table-toolbar">{vouchersGrid.searchBox}</div>
          <ProTable<FinVoucherDto>
            {...listDefaults}
            aria-label="会计凭证"
            rowKey="id"
            columns={vouchersColumns}
            {...vouchersGrid.queryProps}
            key={focusedRecordId ? `${recordType}:${focusedRecordId}` : 'all'}
          />
        </>
      ),
    },
    ...adjustmentTabs.map(({ key, label }) => ({
      key,
      label,
      children: (
        <>
          <div className="admin-table-toolbar">
            {adjustGrids[key].searchBox}
          </div>
          <ProTable<FinManualAdjustDto>
            {...listDefaults}
            aria-label="账簿调账"
            rowKey="id"
            columns={adjustGrids[key].columns}
            {...adjustGrids[key].queryProps}
          />
        </>
      ),
    })),
  ].filter(({ key }) => availableTabs.includes(key));
  return (
    <PageContainer
      {...financeHelpHeader('A3', canViewVouchers ? '会计凭证' : '账簿调账')}
      extra={
        <Space wrap>
          {access.canViewFinanceVouchers && (
            <Link to="/finance/transactions">分录查询</Link>
          )}
          {access.canViewFinanceBizDocs && (
            <Link to="/finance/biz-docs">凭证来源查询</Link>
          )}
          {load.ok && canCreate && acceptsNewWork && (
            <Button type="primary" onClick={() => setCreateOpen(true)}>
              新建账簿调账
            </Button>
          )}
        </Space>
      }
    >
      {!acceptsNewWork &&
        (canCreate ||
          access.canSubmitFinanceAdjust ||
          canApprove ||
          canReject ||
          canReverse) && (
          <Alert
            title="财务工作区已停止受理新调账"
            description={
              canApprove || canReject
                ? '仍可核对分录并处理已提交的账簿调账。'
                : canReverse
                  ? '仍可查询并冲销已过账的账簿调账。'
                  : '已有单据可以查看，暂不能提交新调账。'
            }
            type="warning"
            showIcon
            style={{ marginBottom: 12 }}
          />
        )}
      <FinanceStateView
        state={load.state}
        errorText={load.errorText}
        onRetry={load.retry}
      >
        <ProCard
          key={load.nonce}
          title={
            tables.length === 1 && !canViewVouchers
              ? tables[0].label
              : undefined
          }
          tabs={
            tables.length > 1
              ? {
                  activeKey: availableTabs.includes(tab)
                    ? tab
                    : availableTabs[0],
                  onChange: (k) => setTab(k as TabKey),
                  items: tables,
                }
              : undefined
          }
        >
          {tables.length === 1 ? tables[0].children : null}
        </ProCard>
      </FinanceStateView>

      <ModalForm
        title={
          editingAdjust
            ? `编辑账簿调账 ${editingAdjust.adjustNo}`
            : '新建账簿调账（草稿）'
        }
        open={canCreate && ((acceptsNewWork && createOpen) || !!editingAdjust)}
        onOpenChange={(open) => {
          if (!open) {
            setCreateOpen(false);
            setEditingAdjust(undefined);
          }
        }}
        formRef={adjustFormRef}
        modalProps={{ destroyOnHidden: true, width: 560 }}
        initialValues={
          editingAdjust
            ? {
                amount: editingAdjust.amount,
                currency: editingAdjust.currency || 'CNY',
                debitAccountCode:
                  editingAdjust.lines?.[0]?.accountCode || '1002',
                debitOwnerType: finOwnerTypeName(editingAdjust.debitOwnerType),
                debitOwnerId: editingAdjust.debitOwnerId ?? 'default',
                creditAccountCode: editingAdjust.lines?.[1]?.accountCode,
                reason: editingAdjust.summary,
              }
            : {
                amount: 15,
                currency: 'CNY',
                debitAccountCode: '1002',
                debitOwnerType: 'Channel',
                debitOwnerId: 'default',
                reason: '',
              }
        }
        onFinish={async (values) => {
          if (!canCreate || (!editingAdjust && !acceptsNewWork)) return false;
          try {
            const payload = {
              amount: Number(values.amount),
              currency: values.currency || 'CNY',
              debitAccountCode: String(values.debitAccountCode || '').trim(),
              debitOwnerType: values.debitOwnerType || 'Channel',
              debitOwnerId: values.debitOwnerId ?? '',
              creditAccountCode: values.creditAccountCode
                ? String(values.creditAccountCode).trim()
                : undefined,
              creditOwnerType: editingAdjust?.creditOwnerType,
              creditOwnerId: editingAdjust?.creditOwnerId,
              reason: values.reason || '',
            };
            if (!payload.debitAccountCode || !(payload.amount > 0)) {
              message.error('请填写金额与借方科目');
              return false;
            }
            if (editingAdjust) {
              await updateAdjust(editingAdjust.id, payload);
              setEditingAdjust(undefined);
              message.success('已保存');
            } else {
              await adjustments.create(payload);
              message.success('已创建');
              setCreateOpen(false);
              setTab('drafts');
            }
            adjustGrids.drafts.refresh();
            return true;
          } catch (e) {
            onActionError(e);
            highlightAdjustFields(financeErrorFields(e));
            return false;
          }
        }}
      >
        <ProFormDigit
          name="amount"
          label="金额"
          min={0.01}
          rules={[{ required: true }]}
        />
        <ProFormText
          name="currency"
          label="币种"
          rules={[{ required: true }]}
        />
        <ProFormText
          name="debitAccountCode"
          label="借方科目编码"
          rules={[{ required: true }]}
          placeholder="如 1002"
        />
        <ProFormSelect
          name="debitOwnerType"
          label="借方 OwnerType"
          options={[
            { value: 'Platform', label: 'Platform (0)' },
            { value: 'User', label: 'User (1)' },
            { value: 'Agent', label: 'Agent (2)' },
            { value: 'Channel', label: 'Channel (3)' },
          ]}
          rules={[{ required: true }]}
        />
        <ProFormText
          name="debitOwnerId"
          label="借方 OwnerId"
          fieldProps={{
            autoCapitalize: 'none',
            autoCorrect: 'off',
            spellCheck: false,
          }}
        />
        <ProFormText
          name="creditAccountCode"
          label="贷方科目编码（可空，默认 3101）"
          placeholder="留空=3101"
        />
        <ProFormText
          name="reason"
          label="原因"
          placeholder="草稿可不填，提交时必填"
        />
      </ModalForm>

      <ModalForm<{ rejectReason: string }>
        title={
          rejecting ? `驳回账簿调账 ${rejecting.adjustNo}` : '驳回账簿调账'
        }
        open={canRejectCurrent}
        onOpenChange={(v) => {
          if (!v) setRejecting(undefined);
        }}
        modalProps={{ destroyOnHidden: true, width: 480 }}
        onFinish={async (values) => {
          if (!rejecting || !canRejectCurrent) return false;
          try {
            await adjustments.reject(rejecting.id, values.rejectReason.trim());
            message.success('已驳回');
            setAdjustment(undefined);
            setRejecting(undefined);
            adjustGrids.pending.refresh();
            adjustGrids.drafts.refresh();
            return true;
          } catch (e) {
            onActionError(e);
            if (financeErrorCode(e) === FINANCE_ERROR.InvalidStatus)
              setRejecting(undefined);
            return false;
          }
        }}
      >
        {rejecting && (
          <p>
            {rejecting.summary} · {rejecting.amount} {rejecting.currency}
            ，驳回后退回制单人修改。
          </p>
        )}
        <ProFormTextArea
          name="rejectReason"
          label="驳回意见"
          placeholder="写清驳回原因，制单人会在单据上看到"
          fieldProps={{ rows: 4, maxLength: 500, showCount: true }}
          rules={[
            { required: true, whitespace: true, message: '请填写驳回意见' },
          ]}
        />
      </ModalForm>

      <Drawer
        title={
          adjustDetail ? `账簿调账 ${adjustDetail.adjustNo}` : '账簿调账详情'
        }
        open={!!adjustDetail}
        onClose={() => setAdjustment(undefined)}
        size={600}
        footer={
          adjustDetail?.status === 'Pending' &&
          adjustment?.tab === 'pending' &&
          mayReview(adjustDetail) ? (
            <Space wrap>
              {canReject && (
                <Button danger onClick={() => setRejecting(adjustDetail)}>
                  驳回
                </Button>
              )}
              {canApprove && (
                <Popconfirm
                  title={`审批通过 ${adjustDetail.adjustNo} 并过账？`}
                  description={
                    <>
                      {adjustDetail.summary} · {adjustDetail.amount}{' '}
                      {adjustDetail.currency}
                      <br />借 {adjustDetail.lines?.[0]?.accountCode} / 贷{' '}
                      {adjustDetail.lines?.[1]?.accountCode}
                    </>
                  }
                  onConfirm={async () => {
                    try {
                      await adjustments.approve(adjustDetail.id);
                      setAdjustment(undefined);
                      message.success('已审批并过账');
                      adjustGrids.pending.refresh();
                      adjustGrids.posted.refresh();
                      vouchersGrid.refresh();
                    } catch (e) {
                      onActionError(e);
                    }
                  }}
                >
                  <Button
                    type="primary"
                    disabled={
                      !adjustDetail.lines?.[0]?.accountCode ||
                      !adjustDetail.lines[1]?.accountCode
                    }
                  >
                    审批
                  </Button>
                </Popconfirm>
              )}
            </Space>
          ) : null
        }
      >
        {adjustDetail && (
          <>
            <Descriptions column={1} size="small">
              <Descriptions.Item label="状态">
                {statusTag(adjustDetail.status)}
              </Descriptions.Item>
              <Descriptions.Item label="摘要">
                {adjustDetail.summary}
              </Descriptions.Item>
              <Descriptions.Item label="金额">
                {adjustDetail.amount} {adjustDetail.currency}
              </Descriptions.Item>
              <Descriptions.Item label="申请人">
                <UserNameWithId
                  id={adjustDetail.applicantId}
                  name={adjustDetail.applicantName}
                  kind="员工"
                />
              </Descriptions.Item>
              <Descriptions.Item label="审批人">
                <UserNameWithId
                  id={adjustDetail.auditorId}
                  name={adjustDetail.auditorName}
                  kind="员工"
                />
              </Descriptions.Item>
              {adjustDetail.rejectReason ? (
                <Descriptions.Item label="驳回意见">
                  <span style={{ color: '#d46b08' }}>
                    {adjustDetail.rejectReason}
                  </span>
                </Descriptions.Item>
              ) : null}
            </Descriptions>
            <div className="admin-table-toolbar">{adjustLines.searchBox}</div>
            <Table
              size="middle"
              scroll={{ x: 455 }}
              aria-label="调账分录"
              columns={adjustLineColumns}
              dataSource={adjustLines.dataSource}
              pagination={listDefaults.pagination}
            />
            {adjustDetail.status === 'Rejected' &&
              adjustDetail.applicantId === meId &&
              acceptsNewWork &&
              canCreate && (
                <Space style={{ marginTop: 16 }}>
                  <Button
                    type="primary"
                    onClick={() => reopenDraft(adjustDetail)}
                  >
                    重新编辑
                  </Button>
                </Space>
              )}
          </>
        )}
      </Drawer>

      <Drawer
        title={detail ? `会计凭证 ${detail.voucherNo}` : '会计凭证详情'}
        open={!!detail}
        onClose={() => {
          voucherRequest.current++;
          setDetail(undefined);
        }}
        size={920}
        extra={
          detail && <Link to={voucherEntriesUrl(detail.id)}>查看分录</Link>
        }
      >
        {detail && (
          <>
            <Descriptions column={1} size="small">
              <Descriptions.Item label="业务类型">
                {voucherBusinessTypes[detail.bizType] ?? detail.bizType}
              </Descriptions.Item>
              <Descriptions.Item label="业务阶段">
                {detail.phase}
              </Descriptions.Item>
              <Descriptions.Item label="业务单号">
                <Space wrap>
                  {detail.bizRefId}
                  {detail.bizType === 'deposit' &&
                    detail.bizRefId &&
                    canViewDeposit &&
                    uuidPattern.test(detail.bizRefId) && (
                      <Link to={depositRecordUrl(detail.bizRefId)}>
                        返回充值单
                      </Link>
                    )}
                  {detail.bizType === 'withdraw' &&
                    detail.bizRefId &&
                    canViewWithdrawal &&
                    uuidPattern.test(detail.bizRefId) && (
                      <Link to={withdrawalRecordUrl(detail.bizRefId)}>
                        返回提现单
                      </Link>
                    )}
                  {detail.bizRefId &&
                  detail.bizType === 'wallet-adjust' &&
                  access.canViewBalanceAdjustments ? (
                    <Link to={balanceAdjustmentUrl(detail.bizRefId)}>
                      查看用户余额调账
                    </Link>
                  ) : detail.bizRefId && access.canViewFinanceBizDocs ? (
                    <Link to={voucherSourceUrl(detail.bizRefId)}>
                      查询凭证来源
                    </Link>
                  ) : null}
                </Space>
              </Descriptions.Item>
              <Descriptions.Item label="期间">
                {detail.periodLabel}
              </Descriptions.Item>
              <Descriptions.Item label="状态">
                {detail.status === 'Posted' ? '已过账' : '已冲销'}
              </Descriptions.Item>
              <Descriptions.Item label="摘要">
                {detail.summary || '-'}
              </Descriptions.Item>
              <Descriptions.Item label="借贷合计">
                {detail.debitTotal} / {detail.creditTotal}
              </Descriptions.Item>
            </Descriptions>
            <div className="admin-table-toolbar">
              {voucherEntries.searchBox}
            </div>
            <Table<NonNullable<FinVoucherDto['entries']>[number]>
              size="middle"
              scroll={{ x: 'max-content' }}
              aria-label="凭证分录"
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
};

export default VouchersPage;

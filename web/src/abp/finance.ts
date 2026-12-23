import { request } from '@umijs/max';
import type { AppInitialState } from '@/app';
import { type GridQuery, postGridQuery } from './gridQuery';
import { STORAGE_KEYS } from './storageKeys';
import type { PagedResult } from './types';

export type FinanceListQuery = {
  skipCount?: number;
  maxResultCount?: number;
  sorting?: string;
  filter?: string;
  code?: string;
  name?: string;
  startTime?: string;
  endTime?: string;
  agentId?: string;
  status?: string;
  isDemo?: boolean | null;
  bizType?: string;
  bizRefId?: string;
  phase?: string;
  voucherId?: string;
  userId?: string;
  email?: string;
  includeDemo?: boolean;
};

export type AdjustStatus =
  | 'Draft'
  | 'Pending'
  | 'Rejected'
  | 'Posted'
  | 'Reversed';
export type VoucherStatus = 'Posted' | 'Reversed';
type AccountType = 'Asset' | 'Liability' | 'Equity' | 'Income' | 'Expense';

export type FinAccountDto = {
  id: string;
  code: string;
  name: string;
  type: AccountType;
  normalSide: 'Debit' | 'Credit';
  isSystem: boolean;
  enabled: boolean;
  isActive?: boolean;
  parentId?: string | null;
  hasEntries?: boolean;
};

export type FinPostingRuleDto = {
  id: string;
  bizType: string;
  phase: string;
  version: number;
  status: string;
  debitAccountCode: string;
  creditAccountCode: string;
  summary: string;
};

type FinEntryDto = {
  seq: number;
  accountCode: string;
  accountName: string;
  ownerType?: string;
  ownerId?: string;
  userDisplayName?: string | null;
  debit: number;
  credit: number;
  summary?: string;
  bucket?: string;
  balanceAfter?: number | null;
  debitText?: string;
  creditText?: string;
  changeAmountText?: string;
  balanceAfterText?: string | null;
};

export type FinVoucherDto = {
  id: string;
  voucherNo: string;
  bizType: string;
  bizRefId: string;
  phase: string;
  periodLabel: string;
  status: VoucherStatus;
  debitTotal: number;
  creditTotal: number;
  creatorName?: string;
  creationTime: string;
  summary?: string;
  isDemo?: boolean;
  agentId?: string | null;
  entries?: FinEntryDto[];
  reversalOf?: string | null;
  userId?: string | null;
  userDisplayName?: string | null;
  currency?: string;
  amountText?: string;
  debitTotalText?: string;
  creditTotalText?: string;
  entryCount?: number;
};

export type FinManualAdjustDto = {
  id: string;
  adjustNo: string;
  status: AdjustStatus;
  amount: number;
  currency: string;
  summary: string;
  applicantId: string;
  applicantName: string;
  auditorId?: string | null;
  auditorName?: string | null;
  rejectReason?: string | null;
  voucherId?: string | null;
  debitOwnerType?: FinOwnerTypeName | number;
  debitOwnerId?: string | null;
  creditOwnerType?: FinOwnerTypeName | number;
  creditOwnerId?: string | null;
  creationTime: string;
  lines: {
    accountCode: string;
    debit: number;
    credit: number;
    summary?: string;
  }[];
};

export type FinPeriodDto = {
  id: string;
  year: number;
  month: number;
  label: string;
  status: 'Open' | 'Closed';
  lastPostFailure?: string | null;
};

export type ProjectionDiff = {
  subAccountId: string;
  expected?: string;
  actual?: string;
  diff?: string;
};

export type FinReconcileRunDto = {
  debit?: string;
  credit?: string;
  unbalanced?: boolean;
  projectionDiffs?: ProjectionDiff[];
  id: string;
  type: string;
  rangeStart: string;
  rangeEnd: string;
  diffCount: number;
  status: string;
  createdAt: string;
  excludedDemo: boolean;
};

export type FinBizDocDto = {
  id: string;
  bizType: string;
  bizRefId: string;
  phase: string;
  amount: number;
  currency: string;
  status: string;
  agentId?: string | null;
  isDemo: boolean;
  creationTime: string;
  voucherId?: string | null;
};

export type FinBalanceProjectionDto = {
  id: string;
  ownerType: string;
  ownerId: string;
  ownerName?: string;
  currency: string;
  available: number;
  frozen: number;
  prepayment: number;
  ledgerDerived: number;
  diff: number;
  syncedAt: string;
  agentId?: string | null;
};

export type FinOverviewDto = {
  todayIn: number;
  todayOut: number;
  balanced: boolean;
  unreconciledCount: number;
  availableTotal: number;
  frozenTotal: number;
  prepaymentTotal: number;
  recognizedIncome: number;
  currencyTotals?: {
    currency: string;
    todayIncome: number;
    todayExpense: number;
    available: number;
    frozen: number;
    unearned: number;
    recognizedIncome: number;
    isBalanced: boolean;
  }[];
};

const API = {
  overview: '/api/app/fin-overview',
  account: '/api/app/fin-account',
  postingRule: '/api/app/fin-posting-rule',
  voucher: '/api/app/fin-voucher',
  manualAdjust: '/api/app/fin-manual-adjust',
  period: '/api/app/fin-period',
  reconcileRun: '/api/app/fin-reconcile',
  balanceProjection: '/api/app/fin-ledger/sub-account-balances',
} as const;

export const FINANCE_ERROR = {
  SelfApproveForbidden: 'Finance:Adjust:SelfApproveNotAllowed',
  SubmitDenied: 'Finance:Adjust:SubmitDenied',
  RejectDenied: 'Finance:Adjust:RejectDenied',
  ReverseDenied: 'Finance:Adjust:ReverseDenied',
  NotApplicant: 'Finance:Adjust:NotApplicant',
  CreateDenied: 'Finance:Adjust:CreateDenied',
  ApproveDenied: 'Finance:Adjust:ApproveDenied',
  InvalidStatus: 'Finance:Adjust:InvalidStatus',
  ReopenDenied: 'Finance:Adjust:ReopenDenied',
  RejectReasonRequired: 'Finance:Adjust:RejectReasonRequired',
  AccountSystemReadOnly: 'Finance:Account:SystemReadOnly',
  AccountHasEntries: 'Finance:Account:HasEntries',
  AccountCodeDuplicate: 'Finance:Account:CodeDuplicate',
  AccountHasChildren: 'Finance:Account:HasChildren',
  AccountNotFound: 'Finance:AccountNotFound',
  AccountNotFoundAlt: 'Finance:Account:NotFound',
  InvalidEvent: 'Finance:InvalidEvent',
} as const;

export const ADJUST_STATUS_LABEL: Record<
  AdjustStatus,
  { text: string; color: string }
> = {
  Draft: { text: '草稿', color: 'default' },
  Pending: { text: '待批', color: 'processing' },
  Rejected: { text: '已驳回', color: 'warning' },
  Posted: { text: '已过账', color: 'success' },
  Reversed: { text: '已红冲', color: 'error' },
};

export function canEditAccount(a: { isSystem?: boolean }): boolean {
  return !a.isSystem;
}
export function canDeleteAccount(a: {
  isSystem?: boolean;
  hasEntries?: boolean;
}): boolean {
  return !a.isSystem && !a.hasEntries;
}

const ACCOUNT_TYPES: AccountType[] = [
  'Asset',
  'Liability',
  'Equity',
  'Income',
  'Expense',
];
const NORMAL_SIDES: FinAccountDto['normalSide'][] = ['Debit', 'Credit'];
function enumName<T extends string>(v: unknown, names: T[], fallback: T): T {
  if (typeof v === 'number') return names[v] ?? fallback;
  if (typeof v === 'string' && (names as string[]).includes(v)) return v as T;
  return fallback;
}

function normalizeAccount(
  raw: FinAccountDto & { direction?: unknown },
): FinAccountDto {
  const enabled = raw.enabled ?? raw.isActive ?? true;
  return {
    ...raw,
    type: enumName(raw.type, ACCOUNT_TYPES, 'Asset'),
    normalSide: enumName(
      raw.normalSide ?? raw.direction,
      NORMAL_SIDES,
      'Debit',
    ),
    enabled,
    isActive: raw.isActive ?? enabled,
  };
}

export type FinAccountInput = {
  code: string;
  name: string;
  type: AccountType;
  normalSide: FinAccountDto['normalSide'];
  parentId?: string | null;
};
function toLiveAccountBody(input: FinAccountInput) {
  return {
    code: input.code?.trim(),
    name: input.name?.trim(),
    type: ACCOUNT_TYPES.indexOf(input.type),
    direction: NORMAL_SIDES.indexOf(input.normalSide),
    parentId: input.parentId || null,
  };
}

type FinanceError = {
  code?: string;
  message?: string;
  data?: Record<string, unknown>;
  validationErrors?: unknown;
};

type FinanceFailure = {
  response?: { status?: number; data?: { error?: FinanceError } };
  info?: FinanceError;
  data?: { error?: FinanceError; fields?: unknown };
  error?: FinanceError;
};

function validationMembers(errors: unknown): string[] {
  if (!Array.isArray(errors)) return [];
  return errors.flatMap((item) =>
    Array.isArray(item?.members) ? item.members.map(String) : [],
  );
}

function financeErrorData(error: unknown, key: string): string | undefined {
  const e = error as FinanceFailure;
  const d = e?.response?.data?.error?.data ?? e?.info?.data ?? {};
  const v = d[key] ?? d[key.charAt(0).toLowerCase() + key.slice(1)];
  return v == null ? undefined : String(v);
}

export type AccountOp = 'create' | 'update' | 'delete' | 'toggle';

export function accountErrorText(
  error: unknown,
  op: AccountOp,
  selfId?: string,
): string | null {
  const code = financeErrorCode(error);
  const c = financeErrorData(error, 'Code') ?? '';
  switch (code) {
    case FINANCE_ERROR.AccountSystemReadOnly:
      return `系统科目 ${c} 不能修改或删除`;
    case FINANCE_ERROR.AccountHasEntries:
      return op === 'delete'
        ? `科目 ${c} 已有记账记录，不能删除，可以停用`
        : `科目 ${c} 已有记账记录，不能改类型或方向`;
    case FINANCE_ERROR.AccountCodeDuplicate:
      return `科目编号 ${c} 已存在`;
    case FINANCE_ERROR.AccountHasChildren:
      return '这个科目下面还有子科目，请先删除或移走子科目';
    case FINANCE_ERROR.AccountNotFound:
    case FINANCE_ERROR.AccountNotFoundAlt: {
      const parentId = financeErrorData(error, 'ParentId');
      if (parentId) {
        return selfId && parentId.toLowerCase() === selfId.toLowerCase()
          ? '不能选自己做上级科目'
          : '上级科目不存在，请刷新后重选';
      }
      return '科目不存在，请刷新后重试';
    }
    case FINANCE_ERROR.InvalidEvent:
      return null;
    default:
      if (isFinanceForbidden(error)) return '没有科目管理权限';
      return '操作失败，请稍后重试';
  }
}

export function accountInvalidFields(error: unknown): string[] {
  const toForm = (f: string) => {
    const k = f.trim().toLowerCase();
    if (k === 'type/direction') return ['type', 'normalSide'];
    if (k === 'direction') return ['normalSide'];
    return ['code', 'name', 'type', 'parentid'].includes(k)
      ? [k === 'parentid' ? 'parentId' : k]
      : [];
  };
  if (financeErrorCode(error) === FINANCE_ERROR.InvalidEvent) {
    return toForm(financeErrorData(error, 'Field') || '');
  }
  const errObj = (error as FinanceFailure)?.response?.data?.error;
  const members = validationMembers(errObj?.validationErrors);
  return Array.from(new Set(members.flatMap(toForm)));
}
export function isMock(): boolean {
  if (typeof localStorage !== 'undefined') {
    return localStorage.getItem(STORAGE_KEYS.financeUseMock) === '1';
  }
  return false;
}

const MOCK_FINANCE_USER_ID = 'user-accountant';

export function resolveFinanceUserId(
  fromInitial?: {
    userid?: string;
    id?: string;
  } | null,
): string {
  const id = fromInitial?.userid || fromInitial?.id;
  if (id) return id;
  if (isMock()) return MOCK_FINANCE_USER_ID;
  return '';
}

function uid(prefix: string) {
  return `${prefix}-${Math.random().toString(36).slice(2, 10)}`;
}

const mockAccounts: FinAccountDto[] = [
  {
    id: 'a1',
    code: '1002',
    name: '渠道资金（现金/银行）',
    type: 'Asset',
    normalSide: 'Debit',
    isSystem: true,
    enabled: true,
    hasEntries: true,
  },
  {
    id: 'a2',
    code: '1122',
    name: '应收账款',
    type: 'Asset',
    normalSide: 'Debit',
    isSystem: true,
    enabled: true,
    hasEntries: false,
  },
  {
    id: 'a3',
    code: '2205',
    name: '预收账款',
    type: 'Liability',
    normalSide: 'Credit',
    isSystem: true,
    enabled: true,
    hasEntries: true,
  },
  {
    id: 'a4',
    code: '6002',
    name: '主营业务收入',
    type: 'Income',
    normalSide: 'Credit',
    isSystem: true,
    enabled: true,
    hasEntries: true,
  },
  {
    id: 'a5',
    code: '6602',
    name: '管理费用',
    type: 'Expense',
    normalSide: 'Debit',
    isSystem: false,
    enabled: true,
    hasEntries: false,
  },
  {
    id: 'a6',
    code: '3101',
    name: '人工调整',
    type: 'Equity',
    normalSide: 'Credit',
    isSystem: true,
    enabled: true,
    hasEntries: false,
  },
];

const mockRules: FinPostingRuleDto[] = [
  {
    id: 'r1',
    bizType: 'demo.credit',
    phase: 'pay',
    version: 1,
    status: 'Active',
    debitAccountCode: '1002',
    creditAccountCode: '2205',
    summary: '收款：借渠道资金 / 贷预收账款',
  },
  {
    id: 'r2',
    bizType: 'demo.credit',
    phase: 'recognize',
    version: 1,
    status: 'Active',
    debitAccountCode: '2205',
    creditAccountCode: '6002',
    summary: '确认收入：借预收账款 / 贷主营业务收入',
  },
  {
    id: 'r3',
    bizType: 'manual-adjust',
    phase: 'post',
    version: 2,
    status: 'Active',
    debitAccountCode: '*',
    creditAccountCode: '*',
    summary: '人工调账过账',
  },
];

let mockVouchers: FinVoucherDto[] = [
  {
    id: 'v1',
    voucherNo: 'V-202610-0001',
    bizType: 'demo.credit',
    bizRefId: 'ord-1001',
    phase: 'pay',
    periodLabel: '2026-10',
    status: 'Posted',
    debitTotal: 100,
    creditTotal: 100,
    creatorName: 'system',
    creationTime: '2026-10-10T08:00:00+08:00',
    summary: '收款',
    isDemo: true,
    agentId: 'ag-1',
    entries: [
      {
        seq: 1,
        accountCode: '1002',
        accountName: '渠道资金（现金/银行）',
        debit: 100,
        credit: 0,
      },
      {
        seq: 2,
        accountCode: '2205',
        accountName: '预收账款',
        debit: 0,
        credit: 100,
      },
    ],
  },
  {
    id: 'v2',
    voucherNo: 'V-202610-0002',
    bizType: 'demo.credit',
    bizRefId: 'ord-1001',
    phase: 'recognize',
    periodLabel: '2026-10',
    status: 'Posted',
    debitTotal: 30,
    creditTotal: 30,
    creatorName: 'system',
    creationTime: '2026-10-12T09:00:00+08:00',
    summary: '确认收入',
    isDemo: true,
    agentId: 'ag-1',
    entries: [
      {
        seq: 1,
        accountCode: '2205',
        accountName: '预收账款',
        debit: 30,
        credit: 0,
      },
      {
        seq: 2,
        accountCode: '6002',
        accountName: '主营业务收入',
        debit: 0,
        credit: 30,
      },
    ],
  },
];

let mockAdjusts: FinManualAdjustDto[] = [
  {
    id: 'adj-1',
    adjustNo: 'ADJ-001',
    status: 'Draft',
    amount: 50,
    currency: 'CNY',
    summary: '手续费补记',
    applicantId: 'user-accountant',
    applicantName: '会计甲',
    creationTime: '2026-10-13T10:00:00+08:00',
    lines: [
      { accountCode: '6602', debit: 50, credit: 0, summary: '手续费' },
      { accountCode: '1002', debit: 0, credit: 50, summary: '银行存款' },
    ],
  },
  {
    id: 'adj-2',
    adjustNo: 'ADJ-002',
    status: 'Pending',
    amount: 20,
    currency: 'CNY',
    summary: '预收纠偏',
    applicantId: 'user-accountant',
    applicantName: '会计甲',
    creationTime: '2026-10-13T11:00:00+08:00',
    lines: [
      { accountCode: '2205', debit: 20, credit: 0 },
      { accountCode: '6002', debit: 0, credit: 20 },
    ],
  },
  {
    id: 'adj-3',
    adjustNo: 'ADJ-003',
    status: 'Pending',
    amount: 10,
    currency: 'CNY',
    summary: '老板自测单（用于验自批拦截）',
    applicantId: 'user-boss',
    applicantName: '老板',
    creationTime: '2026-10-13T12:00:00+08:00',
    lines: [
      { accountCode: '3101', debit: 10, credit: 0 },
      { accountCode: '1002', debit: 0, credit: 10 },
    ],
  },
  {
    id: 'adj-4',
    adjustNo: 'ADJ-004',
    status: 'Rejected',
    amount: 15,
    currency: 'CNY',
    summary: '渠道手续费冲回（被驳回，制单人=当前演示用户）',
    applicantId: 'user-boss',
    applicantName: '老板',
    auditorId: 'user-accountant2',
    auditorName: '会计乙',
    rejectReason: '缺少渠道对账单附件，补齐后重新提交',
    creationTime: '2026-10-13T13:00:00+08:00',
    lines: [
      { accountCode: '1002', debit: 15, credit: 0 },
      { accountCode: '6602', debit: 0, credit: 15 },
    ],
  },
  {
    id: 'adj-5',
    adjustNo: 'ADJ-005',
    status: 'Rejected',
    amount: 8,
    currency: 'CNY',
    summary: '他人被驳回单（当前用户不可重新编辑）',
    applicantId: 'user-accountant',
    applicantName: '会计甲',
    auditorId: 'user-boss',
    auditorName: '老板',
    rejectReason: '金额与流水不符',
    creationTime: '2026-10-13T14:00:00+08:00',
    lines: [
      { accountCode: '6602', debit: 8, credit: 0 },
      { accountCode: '1002', debit: 0, credit: 8 },
    ],
  },
];

const mockPeriod: FinPeriodDto = {
  id: 'p-202610',
  year: 2026,
  month: 10,
  label: '2026-10',
  status: 'Open',
  lastPostFailure: null,
};

let mockReconciles: FinReconcileRunDto[] = [
  {
    id: 'rc-1',
    type: 'ledger-internal',
    rangeStart: '2026-10-01',
    rangeEnd: '2026-10-14',
    diffCount: 0,
    status: 'Done',
    createdAt: '2026-10-14T07:00:00+08:00',
    excludedDemo: true,
  },
  {
    id: 'rc-0',
    type: 'ledger-internal',
    rangeStart: '2026-10-01',
    rangeEnd: '2026-10-13',
    diffCount: 0,
    status: 'Done',
    createdAt: '2026-10-13T07:00:00+08:00',
    excludedDemo: false,
  },
];

const mockBizDocs: FinBizDocDto[] = [
  {
    id: 'bd-1',
    bizType: 'demo.credit',
    bizRefId: 'ord-1001',
    phase: 'pay',
    amount: 100,
    currency: 'CNY',
    status: 'Settled',
    agentId: 'ag-1',
    isDemo: true,
    creationTime: '2026-10-10T08:00:00+08:00',
    voucherId: 'v1',
  },
  {
    id: 'bd-2',
    bizType: 'order.pay',
    bizRefId: 'ord-2002',
    phase: 'paid',
    amount: 88,
    currency: 'CNY',
    status: 'Paid',
    agentId: 'ag-2',
    isDemo: false,
    creationTime: '2026-10-11T14:00:00+08:00',
    voucherId: null,
  },
];

const mockBalances: FinBalanceProjectionDto[] = [
  {
    id: 'bal-1',
    ownerType: 'User',
    ownerId: 'u-1',
    ownerName: '用户甲',
    currency: 'CNY',
    available: 120,
    frozen: 30,
    prepayment: 70,
    ledgerDerived: 150,
    diff: 0,
    syncedAt: '2026-10-14T07:30:00+08:00',
    agentId: 'ag-1',
  },
  {
    id: 'bal-2',
    ownerType: 'User',
    ownerId: 'u-2',
    ownerName: '用户乙',
    currency: 'CNY',
    available: 40,
    frozen: 0,
    prepayment: 10,
    ledgerDerived: 55,
    diff: -5,
    syncedAt: '2026-10-14T07:30:00+08:00',
    agentId: 'ag-2',
  },
];

function pageOf<T>(all: readonly T[], q: FinanceListQuery): PagedResult<T> {
  const skip = q.skipCount ?? 0;
  const take = Math.min(q.maxResultCount ?? 20, 100);
  return { totalCount: all.length, items: all.slice(skip, skip + take) };
}

function abpError(code: string, message: string, status = 400): never {
  throw Object.assign(new Error(message), {
    name: 'BizError',
    info: { code, message },
    response: { status, data: { error: { code, message } } },
  });
}

function mapFinanceErrorMessage(code?: string, fallback?: string) {
  switch (code) {
    case FINANCE_ERROR.SelfApproveForbidden:
      return '不能审批自己发起的调账';
    case FINANCE_ERROR.CreateDenied:
      return '没有调账创建权限';
    case FINANCE_ERROR.ApproveDenied:
      return '没有调账审批权限';
    case FINANCE_ERROR.InvalidStatus:
      return '单据状态已变化，请刷新';
    case FINANCE_ERROR.ReopenDenied:
      return '只有制单人可以重新编辑';
    case FINANCE_ERROR.RejectReasonRequired:
      return '请填写驳回意见';
    case FINANCE_ERROR.SubmitDenied:
      return '没有调账提交权限';
    case FINANCE_ERROR.RejectDenied:
      return '没有调账驳回权限';
    case FINANCE_ERROR.ReverseDenied:
      return '没有调账冲销权限';
    case FINANCE_ERROR.NotApplicant:
      return '只有申请人本人可操作';
    case FINANCE_ERROR.AccountSystemReadOnly:
      return '系统科目不能修改或删除';
    case FINANCE_ERROR.AccountHasEntries:
      return '科目已有记账记录，不能删除，可以停用';
    default:
      return fallback || '操作失败';
  }
}

export function financeErrorFields(error: unknown): string[] {
  const e = error as FinanceFailure;
  const errObj = e?.response?.data?.error ?? e?.data?.error ?? e?.error;
  const candidates = [
    errObj?.data?.fields,
    e?.info?.data?.fields,
    e?.data?.fields,
    errObj?.data?.Fields,
  ];
  const out: string[] = [];
  for (const c of candidates) {
    if (typeof c === 'string') out.push(...c.split(/[,;\s]+/));
    else if (Array.isArray(c)) out.push(...c.map(String));
  }
  const names = out.concat(validationMembers(errObj?.validationErrors));
  const fields = Array.from(
    new Set(names.map((s) => s.trim()).filter(Boolean)),
  );
  return fields.map((s) => s.charAt(0).toLowerCase() + s.slice(1));
}

export function financeErrorCode(error: unknown): string | undefined {
  const e = error as FinanceFailure;
  return e?.info?.code || e?.response?.data?.error?.code;
}

export function isFinanceForbidden(error: unknown): boolean {
  return (error as FinanceFailure)?.response?.status === 403;
}

export function financeErrorText(error: unknown): string {
  const e = error as FinanceFailure;
  const msg = e?.info?.message || e?.response?.data?.error?.message;
  return mapFinanceErrorMessage(financeErrorCode(error), msg);
}

async function liveGet<T>(url: string, params?: Record<string, unknown>) {
  return request<T>(url, { method: 'GET', params });
}
async function livePost<T>(
  url: string,
  data?: unknown,
  opts?: Record<string, unknown>,
) {
  return request<T>(url, { method: 'POST', data, ...opts });
}
async function livePut<T>(
  url: string,
  data?: unknown,
  opts?: Record<string, unknown>,
) {
  return request<T>(url, { method: 'PUT', data, ...opts });
}
async function liveDelete<T>(url: string, opts?: Record<string, unknown>) {
  return request<T>(url, { method: 'DELETE', ...opts });
}

const PAGE_HANDLED_WRITE = { skipErrorHandler: true } as const;

export async function getFinanceOverview(): Promise<FinOverviewDto> {
  if (!isMock()) {
    const raw = await liveGet<Record<string, unknown>>(API.overview);
    const num = (v: unknown) => Number(v || 0);
    return {
      todayIn: num(raw.todayIncome),
      todayOut: num(raw.todayExpense),
      balanced: raw.isBalanced !== false,
      unreconciledCount: num(raw.unreconciledCount),
      availableTotal: num(raw.availableTotal),
      frozenTotal: num(raw.frozenTotal),
      prepaymentTotal: num(raw.unearnedTotal),
      recognizedIncome: num(raw.recognizedIncomeTotal),
      currencyTotals: Array.isArray(raw.currencyTotals)
        ? (raw.currencyTotals as Record<string, unknown>[]).map((row) => ({
            currency: String(row.currency ?? ''),
            todayIncome: num(row.todayIncome),
            todayExpense: num(row.todayExpense),
            available: num(row.available),
            frozen: num(row.frozen),
            unearned: num(row.unearned),
            recognizedIncome: num(row.recognizedIncome),
            isBalanced: row.isBalanced !== false,
          }))
        : [],
    };
  }
  return {
    todayIn: 188,
    todayOut: 20,
    balanced: true,
    unreconciledCount: 1,
    availableTotal: 160,
    frozenTotal: 30,
    prepaymentTotal: 80,
    recognizedIncome: 30,
  };
}

export async function getAccounts(
  q: FinanceListQuery = {},
): Promise<PagedResult<FinAccountDto>> {
  if (!isMock()) {
    const page = await liveGet<PagedResult<FinAccountDto>>(
      API.account,
      q as Record<string, unknown>,
    );
    return { ...page, items: (page.items || []).map(normalizeAccount) };
  }
  let list = mockAccounts;
  if (q.filter) {
    const f = q.filter.toLowerCase();
    list = list.filter((x) => x.code.includes(f) || x.name.includes(f));
  }
  if (q.code) {
    const c = q.code.toLowerCase();
    list = list.filter((x) => x.code.toLowerCase().includes(c));
  }
  if (q.name) {
    const n = q.name.toLowerCase();
    list = list.filter((x) => x.name.toLowerCase().includes(n));
  }
  return pageOf(list, q);
}

export async function createAccount(
  input: FinAccountInput,
): Promise<FinAccountDto> {
  if (!isMock()) {
    return normalizeAccount(
      await request(API.account, {
        method: 'POST',
        data: toLiveAccountBody(input),
        ...PAGE_HANDLED_WRITE,
      }),
    );
  }
  const row: FinAccountDto = {
    id: uid('a'),
    code: input.code,
    name: input.name,
    type: input.type,
    normalSide: input.normalSide,
    parentId: input.parentId ?? null,
    isSystem: false,
    enabled: true,
    hasEntries: false,
  };
  mockAccounts.push(row);
  return row;
}

function findAccountIndex(id: string) {
  const index = mockAccounts.findIndex((account) => account.id === id);
  if (index < 0) abpError(FINANCE_ERROR.AccountNotFound, '科目不存在', 404);
  return index;
}

export async function updateAccount(
  id: string,
  input: FinAccountInput,
): Promise<FinAccountDto> {
  if (!isMock()) {
    return normalizeAccount(
      await request(`${API.account}/${id}`, {
        method: 'PUT',
        data: toLiveAccountBody(input),
        ...PAGE_HANDLED_WRITE,
      }),
    );
  }
  const i = findAccountIndex(id);
  mockAccounts[i] = { ...mockAccounts[i], ...input, id };
  return mockAccounts[i];
}

export async function setAccountActive(
  id: string,
  active: boolean,
): Promise<FinAccountDto> {
  if (!isMock()) {
    return normalizeAccount(
      await request(`${API.account}/${id}${active ? '/enable' : '/disable'}`, {
        method: 'POST',
        ...PAGE_HANDLED_WRITE,
      }),
    );
  }
  const row = mockAccounts[findAccountIndex(id)];
  row.enabled = active;
  row.isActive = active;
  return row;
}

export async function deleteAccount(id: string): Promise<void> {
  if (!isMock()) {
    await request(`${API.account}/${id}`, {
      method: 'DELETE',
      ...PAGE_HANDLED_WRITE,
    });
    return;
  }
  const idx = findAccountIndex(id);
  const row = mockAccounts[idx];
  if (row.isSystem)
    abpError(FINANCE_ERROR.AccountSystemReadOnly, '系统科目不可删');
  if (row.hasEntries)
    abpError(FINANCE_ERROR.AccountHasEntries, '有分录的科目不可删，只能停用');
  mockAccounts.splice(idx, 1);
}

export async function getPostingRules(
  q: FinanceListQuery = {},
): Promise<PagedResult<FinPostingRuleDto>> {
  if (!isMock()) {
    const response = await liveGet<{
      items: {
        id: string;
        bizType: string;
        phase: string;
        version: number;
        status: number | string;
        templateJson: string;
        description?: string;
      }[];
    }>(API.postingRule, q as Record<string, unknown>);
    const items = response.items.map((rule) => {
      const lines = JSON.parse(rule.templateJson) as {
        debit?: string;
        credit?: string;
        Debit?: string;
        Credit?: string;
      }[];
      return {
        id: rule.id,
        bizType: rule.bizType,
        phase: rule.phase,
        version: rule.version,
        status:
          typeof rule.status === 'number'
            ? ['Draft', 'Approved', 'Deprecated'][rule.status]
            : rule.status,
        debitAccountCode: lines
          .map((line) => line.debit ?? line.Debit)
          .filter(Boolean)
          .join(' / '),
        creditAccountCode: lines
          .map((line) => line.credit ?? line.Credit)
          .filter(Boolean)
          .join(' / '),
        summary: rule.description ?? '',
      };
    });
    return { items, totalCount: items.length };
  }
  return pageOf(mockRules, q);
}

export function mapVoucherStatus(v: unknown): VoucherStatus {
  const n = typeof v === 'number' ? v : Number(v);
  if (n === 1 || v === 'Reversed') return 'Reversed';
  return 'Posted';
}

function fromLiveVoucher(raw: Record<string, unknown>): FinVoucherDto {
  const id = String(raw.id || '');
  return {
    id,
    voucherNo: (raw.voucherNo as string) ?? '',
    bizType: String(raw.bizType || ''),
    bizRefId: String(raw.bizRefId || ''),
    phase: String(raw.phase || ''),
    periodLabel: (raw.periodLabel as string) ?? '',
    status: mapVoucherStatus(raw.status),
    debitTotal: Number(raw.totalDebit ?? raw.debitTotal ?? 0),
    creditTotal: Number(raw.totalCredit ?? raw.creditTotal ?? 0),
    creationTime: String(raw.creationTime || ''),
    summary: (raw.summary as string) ?? undefined,
    isDemo: Boolean(raw.isDemo),
    agentId: (raw.agentId as string | null) ?? null,
    reversalOf: (raw.reversalOf as string | null) ?? null,
    userId: (raw.userId as string | null) ?? null,
    userDisplayName: (raw.userDisplayName as string) ?? null,
    currency: String(raw.currency || ''),
    amountText: String(raw.amountText ?? raw.amount ?? ''),
    debitTotalText: String(
      raw.totalDebitText ?? raw.totalDebit ?? raw.debitTotal ?? 0,
    ),
    creditTotalText: String(
      raw.totalCreditText ?? raw.totalCredit ?? raw.creditTotal ?? 0,
    ),
    entryCount: Number(raw.entryCount ?? 0),
    entries: Array.isArray(raw.entries)
      ? (raw.entries as Record<string, unknown>[]).map((en) => ({
          seq: Number(en.seq ?? 0),
          accountCode: String(en.accountCode || ''),
          accountName: String(en.accountName || ''),
          ownerType:
            en.ownerType != null ? finOwnerTypeName(en.ownerType) : undefined,
          ownerId: en.ownerId != null ? String(en.ownerId) : undefined,
          userDisplayName: (en.userDisplayName as string) ?? null,
          debit: Number(en.debit ?? 0),
          credit: Number(en.credit ?? 0),
          bucket: String(en.bucket || ''),
          balanceAfter:
            en.balanceAfter == null ? null : Number(en.balanceAfter),
          debitText: String(en.debitText ?? en.debit ?? 0),
          creditText: String(en.creditText ?? en.credit ?? 0),
          changeAmountText:
            en.changeAmountText == null
              ? undefined
              : String(en.changeAmountText),
          balanceAfterText:
            en.balanceAfterText == null
              ? en.balanceAfter == null
                ? null
                : String(en.balanceAfter)
              : String(en.balanceAfterText),
        }))
      : undefined,
  };
}

export async function getVouchers(
  q: FinanceListQuery = {},
): Promise<PagedResult<FinVoucherDto>> {
  if (!isMock()) {
    const page = await liveGet<{
      totalCount: number;
      items: Record<string, unknown>[];
    }>(API.voucher, {
      SkipCount: q.skipCount,
      MaxResultCount: q.maxResultCount,
      Filter: q.filter,
      VoucherId: q.voucherId,
      UserId: q.userId,
      Email: q.email,
      BizType: q.bizType,
      BizRefId: q.bizRefId,
      Phase: q.phase,
      StartTime: q.startTime,
      EndTime: q.endTime,
      Status: q.status,
      AgentId: q.agentId,
      IsDemo: q.isDemo,
    });
    return {
      totalCount: page.totalCount,
      items: (page.items || []).map(fromLiveVoucher),
    };
  }
  let list = mockVouchers;
  if (q.filter) {
    const f = q.filter.toLowerCase();
    list = list.filter(
      (x) =>
        x.voucherNo.toLowerCase().includes(f) ||
        (x.summary || '').toLowerCase().includes(f),
    );
  }
  if (q.bizType) list = list.filter((x) => x.bizType === q.bizType);
  if (q.bizRefId) list = list.filter((x) => x.bizRefId === q.bizRefId);
  if (q.voucherId) list = list.filter((x) => x.id === q.voucherId);
  if (q.userId) list = list.filter((x) => x.userId === q.userId);
  if (q.phase) list = list.filter((x) => x.phase === q.phase);
  const startTime = q.startTime;
  const endTime = q.endTime;
  if (startTime) list = list.filter((x) => x.creationTime >= startTime);
  if (endTime) list = list.filter((x) => x.creationTime < endTime);
  if (q.agentId) list = list.filter((x) => x.agentId === q.agentId);
  if (q.isDemo === true) list = list.filter((x) => x.isDemo);
  if (q.isDemo === false) list = list.filter((x) => !x.isDemo);
  return pageOf(list, q);
}

export async function getVoucher(id: string): Promise<FinVoucherDto> {
  if (!isMock())
    return fromLiveVoucher(
      await liveGet<Record<string, unknown>>(`${API.voucher}/${id}`),
    );
  const row = mockVouchers.find((x) => x.id === id);
  if (!row) abpError('Finance:Voucher:NotFound', '凭证不存在', 404);
  return row;
}

export async function reverseVoucher(id: string): Promise<FinVoucherDto> {
  if (!isMock())
    return fromLiveVoucher(
      await livePost<Record<string, unknown>>(`${API.voucher}/${id}/reverse`),
    );
  const row = mockVouchers.find((x) => x.id === id);
  if (!row) abpError('Finance:Voucher:NotFound', '凭证不存在', 404);
  if (row.status !== 'Posted')
    abpError('Finance:Voucher:InvalidStatus', '仅已过账凭证可红冲');
  row.status = 'Reversed';
  const rev: FinVoucherDto = {
    ...row,
    id: uid('v'),
    voucherNo: `${row.voucherNo}-R`,
    status: 'Posted',
    reversalOf: row.id,
    creationTime: new Date().toISOString(),
    summary: `红冲 ${row.voucherNo}`,
    entries: row.entries?.map((e) => ({
      ...e,
      debit: e.credit,
      credit: e.debit,
    })),
  };
  mockVouchers = [rev, ...mockVouchers];
  return rev;
}

const ADJUST_STATUS_FROM_API: AdjustStatus[] = [
  'Draft',
  'Pending',
  'Rejected',
  'Posted',
  'Reversed',
];

function mapAdjustStatus(v: unknown): AdjustStatus {
  if (typeof v === 'number' && v >= 0 && v < ADJUST_STATUS_FROM_API.length)
    return ADJUST_STATUS_FROM_API[v];
  if (typeof v === 'string' && (ADJUST_STATUS_FROM_API as string[]).includes(v))
    return v as AdjustStatus;
  return 'Draft';
}

export type FinOwnerTypeName = 'Platform' | 'User' | 'Agent' | 'Channel';
const FIN_OWNER_TYPE: Record<FinOwnerTypeName, number> = {
  Platform: 0,
  User: 1,
  Agent: 2,
  Channel: 3,
};
const FIN_OWNER_NAME_BY_CODE: FinOwnerTypeName[] = Object.keys(
  FIN_OWNER_TYPE,
) as FinOwnerTypeName[];

export function finOwnerTypeName(v: unknown): FinOwnerTypeName {
  if (typeof v === 'number' && v >= 0 && v < FIN_OWNER_NAME_BY_CODE.length)
    return FIN_OWNER_NAME_BY_CODE[v];
  if (typeof v === 'string' && Object.hasOwn(FIN_OWNER_TYPE, v))
    return v as FinOwnerTypeName;
  return 'Channel';
}

export type CreateUpdateFinManualAdjustInput = {
  amount: number;
  currency: string;
  debitAccountCode: string;
  debitOwnerType?: FinOwnerTypeName | number;
  debitOwnerId?: string | null;
  creditAccountCode?: string | null;
  creditOwnerType?: FinOwnerTypeName | number;
  creditOwnerId?: string | null;
  reason?: string | null;
  summary?: string;
  lines?: FinManualAdjustDto['lines'];
};

function toLiveAdjustBody(input: CreateUpdateFinManualAdjustInput) {
  const lines = input.lines || [];
  const debitLine = lines.find((l) => Number(l.debit || 0) > 0) || lines[0];
  const creditLine = lines.find((l) => Number(l.credit || 0) > 0) || lines[1];
  const amount =
    Number(input.amount) ||
    lines.reduce((sum, l) => sum + Number(l.debit || 0), 0) ||
    lines.reduce((sum, l) => sum + Number(l.credit || 0), 0);
  const coerceOwner = (
    v: FinOwnerTypeName | number | undefined,
    fallback: number,
  ) => {
    if (typeof v === 'number') return v;
    if (typeof v === 'string' && v in FIN_OWNER_TYPE)
      return FIN_OWNER_TYPE[v as FinOwnerTypeName];
    return fallback;
  };
  const body: Record<string, unknown> = {
    amount,
    currency: input.currency || 'CNY',
    debitAccountCode: input.debitAccountCode || debitLine?.accountCode || '',
    debitOwnerType: coerceOwner(input.debitOwnerType, FIN_OWNER_TYPE.Channel),
    debitOwnerId: input.debitOwnerId ?? 'default',
    reason: input.reason ?? input.summary ?? undefined,
  };
  const creditCode = input.creditAccountCode || creditLine?.accountCode;
  if (creditCode) body.creditAccountCode = creditCode;
  if (input.creditOwnerType !== undefined && input.creditOwnerType !== null) {
    body.creditOwnerType = coerceOwner(
      input.creditOwnerType as FinOwnerTypeName | number | undefined,
      FIN_OWNER_TYPE.Platform,
    );
  }
  if (input.creditOwnerId) body.creditOwnerId = input.creditOwnerId;
  return body;
}
function fromLiveAdjust(raw: Record<string, unknown>): FinManualAdjustDto {
  const debit = String(raw.debitAccountCode || '');
  const credit = String(raw.creditAccountCode || '');
  const amount = Number(raw.amount || 0);
  const reason = String(raw.reason || raw.summary || '');
  const id = String(raw.id || '');
  return {
    id,
    adjustNo: String(raw.adjustNo || (id ? `ADJ-${id.slice(0, 8)}` : '')),
    status: mapAdjustStatus(raw.status),
    amount,
    currency: String(raw.currency || 'CNY'),
    summary: reason,
    applicantId: String(raw.applicantId || ''),
    applicantName: String(raw.applicantName || ''),
    auditorId: (raw.auditorId as string) ?? null,
    auditorName: (raw.auditorName as string) ?? null,
    rejectReason: (raw.rejectReason as string) ?? null,
    voucherId: (raw.voucherId as string) ?? null,
    debitOwnerType: finOwnerTypeName(raw.debitOwnerType),
    debitOwnerId:
      raw.debitOwnerId != null ? String(raw.debitOwnerId) : 'default',
    creditOwnerType:
      raw.creditOwnerType == null
        ? undefined
        : finOwnerTypeName(raw.creditOwnerType),
    creditOwnerId: (raw.creditOwnerId as string | null) ?? null,
    creationTime: String(
      raw.creationTime || raw.submittedAt || new Date().toISOString(),
    ),
    lines: [
      { accountCode: debit, debit: amount, credit: 0, summary: reason },
      {
        accountCode: credit || debit,
        debit: 0,
        credit: amount,
        summary: reason,
      },
    ],
  };
}

type DemoActor = { id: string; name: string };

function createDemoAdjust(
  input: CreateUpdateFinManualAdjustInput,
  applicant: DemoActor,
) {
  const debitCode =
    input.debitAccountCode || input.lines?.[0]?.accountCode || '1002';
  const creditCode =
    input.creditAccountCode || input.lines?.[1]?.accountCode || '3101';
  const reason = input.reason ?? input.summary ?? '';
  const row: FinManualAdjustDto = {
    id: uid('adj'),
    adjustNo: `ADJ-${String(mockAdjusts.length + 1).padStart(3, '0')}`,
    status: 'Draft',
    amount: input.amount,
    currency: input.currency || 'CNY',
    summary: reason,
    applicantId: applicant.id,
    applicantName: applicant.name,
    creationTime: new Date().toISOString(),
    lines: input.lines || [
      {
        accountCode: debitCode,
        debit: input.amount,
        credit: 0,
        summary: reason,
      },
      {
        accountCode: creditCode,
        debit: 0,
        credit: input.amount,
        summary: reason,
      },
    ],
  };
  mockAdjusts = [row, ...mockAdjusts];
  return row;
}

function findAdjust(id: string) {
  const i = mockAdjusts.findIndex((x) => x.id === id);
  if (i < 0) abpError('Finance:Adjust:NotFound', '调账不存在', 404);
  return i;
}

function requireAdjustStatus(cur: FinManualAdjustDto, expected: AdjustStatus) {
  if (cur.status !== expected) {
    abpError(
      FINANCE_ERROR.InvalidStatus,
      mapFinanceErrorMessage(FINANCE_ERROR.InvalidStatus),
    );
  }
}

export async function updateAdjust(
  id: string,
  input:
    | CreateUpdateFinManualAdjustInput
    | Partial<
        Pick<FinManualAdjustDto, 'summary' | 'amount' | 'lines' | 'currency'>
      >,
): Promise<FinManualAdjustDto> {
  if (!isMock()) {
    const raw = await livePut<Record<string, unknown>>(
      `${API.manualAdjust}/${id}`,
      toLiveAdjustBody(input as CreateUpdateFinManualAdjustInput),
      PAGE_HANDLED_WRITE,
    );
    return fromLiveAdjust(raw);
  }
  const i = findAdjust(id);
  const cur = mockAdjusts[i];
  requireAdjustStatus(cur, 'Draft');
  mockAdjusts[i] = { ...cur, ...input, id, status: cur.status };
  return mockAdjusts[i];
}

export async function deleteAdjust(id: string): Promise<void> {
  if (!isMock())
    return liveDelete(`${API.manualAdjust}/${id}`, PAGE_HANDLED_WRITE);
  const i = findAdjust(id);
  requireAdjustStatus(mockAdjusts[i], 'Draft');
  mockAdjusts.splice(i, 1);
}

export async function getAdjust(id: string): Promise<FinManualAdjustDto> {
  if (!isMock()) {
    const raw = await liveGet<Record<string, unknown>>(
      `${API.manualAdjust}/${id}`,
    );
    return fromLiveAdjust(raw);
  }
  return mockAdjusts[findAdjust(id)];
}

export async function submitAdjust(id: string): Promise<FinManualAdjustDto> {
  if (!isMock()) {
    const raw = await livePost<Record<string, unknown>>(
      `${API.manualAdjust}/${id}/submit`,
      undefined,
      PAGE_HANDLED_WRITE,
    );
    return fromLiveAdjust(raw);
  }
  const i = findAdjust(id);
  requireAdjustStatus(mockAdjusts[i], 'Draft');
  mockAdjusts[i] = { ...mockAdjusts[i], status: 'Pending' };
  return mockAdjusts[i];
}

const liveAdjustmentClient = {
  async create(input: CreateUpdateFinManualAdjustInput) {
    return fromLiveAdjust(
      await livePost<Record<string, unknown>>(
        API.manualAdjust,
        toLiveAdjustBody(input),
        PAGE_HANDLED_WRITE,
      ),
    );
  },
  async approve(id: string) {
    return fromLiveAdjust(
      await livePost<Record<string, unknown>>(
        `${API.manualAdjust}/${id}/approve`,
        undefined,
        PAGE_HANDLED_WRITE,
      ),
    );
  },
  async reject(id: string, rejectReason: string) {
    return fromLiveAdjust(
      await livePost<Record<string, unknown>>(
        `${API.manualAdjust}/${id}/reject`,
        { rejectReason },
        PAGE_HANDLED_WRITE,
      ),
    );
  },
};

const demoAdjustmentDenialCodes = {
  Create: FINANCE_ERROR.CreateDenied,
  Approve: FINANCE_ERROR.ApproveDenied,
  Reject: FINANCE_ERROR.RejectDenied,
};

function postDemoAdjustment(i: number, auditor: DemoActor) {
  const cur = mockAdjusts[i];
  const voucher: FinVoucherDto = {
    id: uid('v'),
    voucherNo: `V-ADJ-${cur.adjustNo}`,
    bizType: 'manual-adjust',
    bizRefId: cur.id,
    phase: 'post',
    periodLabel: '2026-10',
    status: 'Posted',
    debitTotal: cur.amount,
    creditTotal: cur.amount,
    creatorName: auditor.name,
    creationTime: new Date().toISOString(),
    summary: cur.summary,
    isDemo: false,
    entries: cur.lines.map((l, idx) => ({
      seq: idx + 1,
      accountCode: l.accountCode,
      accountName: l.accountCode,
      debit: l.debit,
      credit: l.credit,
      summary: l.summary,
    })),
  };
  mockVouchers = [voucher, ...mockVouchers];
  mockAdjusts[i] = {
    ...cur,
    status: 'Posted',
    auditorId: auditor.id,
    auditorName: auditor.name,
    voucherId: voucher.id,
  };
  return mockAdjusts[i];
}

export function getAdjustmentClient(
  session: Pick<AppInitialState, 'currentUser' | 'grantedPolicies'> | undefined,
): typeof liveAdjustmentClient {
  if (!isMock()) return liveAdjustmentClient;
  const actor = {
    id: resolveFinanceUserId(session?.currentUser),
    name:
      session?.currentUser?.name ||
      session?.currentUser?.userName ||
      '当前用户',
  };
  const policies = session?.grantedPolicies;
  function requireDemoAction(action: keyof typeof demoAdjustmentDenialCodes) {
    if (policies?.[`Finance.Adjust.${action}`] === true) return;
    const code = demoAdjustmentDenialCodes[action];
    abpError(code, mapFinanceErrorMessage(code), 403);
  }

  function pendingForReview(id: string, action: 'Approve' | 'Reject') {
    requireDemoAction(action);
    const i = findAdjust(id);
    const adjustment = mockAdjusts[i];
    requireAdjustStatus(adjustment, 'Pending');
    if (
      adjustment.applicantId === actor.id &&
      policies?.['Finance.Adjust.ApproveOwn'] !== true
    ) {
      abpError('Client:Forbidden', '没有权限执行此操作。', 403);
    }
    return i;
  }
  return {
    async create(input) {
      requireDemoAction('Create');
      return createDemoAdjust(input, actor);
    },
    async approve(id) {
      return postDemoAdjustment(pendingForReview(id, 'Approve'), actor);
    },
    async reject(id, rejectReason) {
      const reason = rejectReason.trim();
      if (!reason) {
        abpError(
          FINANCE_ERROR.RejectReasonRequired,
          mapFinanceErrorMessage(FINANCE_ERROR.RejectReasonRequired),
        );
      }
      const i = pendingForReview(id, 'Reject');
      mockAdjusts[i] = {
        ...mockAdjusts[i],
        status: 'Rejected',
        auditorId: actor.id,
        auditorName: actor.name,
        rejectReason: reason,
      };
      return mockAdjusts[i];
    },
  };
}

export async function reopenAdjust(
  id: string,
  me: { id: string; canCreate: boolean },
): Promise<FinManualAdjustDto> {
  if (!isMock()) {
    const raw = await livePost<Record<string, unknown>>(
      `${API.manualAdjust}/${id}/reopen`,
      undefined,
      PAGE_HANDLED_WRITE,
    );
    return fromLiveAdjust(raw);
  }
  const i = findAdjust(id);
  const cur = mockAdjusts[i];
  if (!me.canCreate) {
    abpError(
      FINANCE_ERROR.CreateDenied,
      mapFinanceErrorMessage(FINANCE_ERROR.CreateDenied),
      403,
    );
  }
  if (cur.applicantId !== me.id) {
    abpError(
      FINANCE_ERROR.ReopenDenied,
      mapFinanceErrorMessage(FINANCE_ERROR.ReopenDenied),
      403,
    );
  }
  requireAdjustStatus(cur, 'Rejected');
  mockAdjusts[i] = { ...cur, status: 'Draft' };
  return mockAdjusts[i];
}

export async function reverseAdjust(id: string): Promise<FinManualAdjustDto> {
  if (!isMock()) {
    const raw = await livePost<Record<string, unknown>>(
      `${API.manualAdjust}/${id}/reverse`,
      undefined,
      PAGE_HANDLED_WRITE,
    );
    return fromLiveAdjust(raw);
  }
  const i = findAdjust(id);
  const cur = mockAdjusts[i];
  requireAdjustStatus(cur, 'Posted');
  mockAdjusts[i] = { ...cur, status: 'Reversed' };
  return mockAdjusts[i];
}

export async function getCurrentPeriod(): Promise<FinPeriodDto> {
  if (!isMock()) return liveGet(`${API.period}/current`);
  return mockPeriod;
}

function parseJsonObj(v: unknown): Record<string, unknown> {
  if (v && typeof v === 'object') return v as Record<string, unknown>;
  if (typeof v !== 'string' || !v) return {};
  try {
    return (
      JSON.parse(
        v,
        (_key: string, value: unknown, context?: { source?: string }) =>
          typeof value === 'number' ? (context?.source ?? value) : value,
      ) ?? {}
    );
  } catch {
    return {};
  }
}
function fromLiveReconcile(raw: Record<string, unknown>): FinReconcileRunDto {
  const scope = parseJsonObj(raw.scopeJson);
  const diff = parseJsonObj(raw.diffJson);
  const rows: Record<string, unknown>[] = Array.isArray(diff.projectionDiffs)
    ? diff.projectionDiffs
    : [];
  const amount = (value: unknown) =>
    typeof value === 'string' || Number.isSafeInteger(value)
      ? String(value)
      : undefined;
  const projectionDiffs = rows
    .filter((row) => row && (row.SubAccountId || row.subAccountId))
    .map((row) => ({
      subAccountId: String(row.SubAccountId ?? row.subAccountId),
      expected: amount(row.Expected ?? row.expected),
      actual: amount(row.Actual ?? row.actual),
      diff: amount(row.Diff ?? row.diff),
    }));
  const unbalanced = diff.unbalanced === true;
  const diffCount = Math.max(
    typeof raw.diffCount === 'number' ? raw.diffCount : 0,
    rows.length + Number(unbalanced),
    raw.hasDiff ? 1 : 0,
  );
  const includeDemo = (raw.includeDemo ?? scope.includeDemo) === true;
  return {
    id: String(raw.id || ''),
    type: String(raw.runType || raw.type || ''),
    rangeStart: String(raw.rangeStart || scope.rangeStart || ''),
    rangeEnd: String(raw.rangeEnd || scope.rangeEnd || ''),
    debit: amount(diff.debit),
    credit: amount(diff.credit),
    unbalanced,
    projectionDiffs,
    diffCount,
    status: String(raw.status || (diffCount > 0 ? 'HasDiff' : 'Done')),
    createdAt: String(raw.createdAt || raw.creationTime || ''),
    excludedDemo: !includeDemo,
  };
}

export async function getReconcileRuns(
  q: FinanceListQuery = {},
): Promise<PagedResult<FinReconcileRunDto>> {
  if (!isMock()) {
    const res = await liveGet<PagedResult<Record<string, unknown>>>(
      API.reconcileRun,
      { ...q, includeDemo: !!q.includeDemo } as Record<string, unknown>,
    );
    return {
      totalCount: res?.totalCount ?? 0,
      items: (res?.items ?? []).map(fromLiveReconcile),
    };
  }
  const list = q.includeDemo
    ? mockReconciles
    : mockReconciles.filter((x) => x.excludedDemo);
  return pageOf(list, q);
}

export async function runReconcile(input: {
  rangeStart: string;
  rangeEnd: string;
  includeDemo?: boolean;
}): Promise<FinReconcileRunDto> {
  if (!isMock()) {
    const raw = await livePost<Record<string, unknown>>(
      `${API.reconcileRun}/run`,
      { ...input, includeDemo: !!input.includeDemo },
      PAGE_HANDLED_WRITE,
    );
    return fromLiveReconcile(raw);
  }
  const row: FinReconcileRunDto = {
    id: uid('rc'),
    type: 'ledger-internal',
    rangeStart: input.rangeStart,
    rangeEnd: input.rangeEnd,
    diffCount: 0,
    status: 'Done',
    createdAt: new Date().toISOString(),
    excludedDemo: !input.includeDemo,
  };
  mockReconciles = [row, ...mockReconciles];
  return row;
}

type SubAccountBalanceRow = {
  accountCode: string;
  ownerType: number;
  ownerId: string;
  currency: string;
  balance: number;
};

function aggregateBalanceRows(
  rows: SubAccountBalanceRow[],
): FinBalanceProjectionDto[] {
  const users = new Map<string, FinBalanceProjectionDto>();
  const others: FinBalanceProjectionDto[] = [];
  for (const r of rows) {
    if (r.ownerType === 1) {
      const key = `${r.ownerId}|${r.currency}`;
      const row =
        users.get(key) ??
        ({
          id: key,
          ownerType: 'User',
          ownerId: r.ownerId,
          currency: r.currency,
          available: 0,
          frozen: 0,
          prepayment: 0,
          ledgerDerived: 0,
          diff: 0,
          syncedAt: new Date().toISOString(),
        } satisfies FinBalanceProjectionDto);
      if (r.accountCode === '2201') row.available = r.balance;
      else if (r.accountCode === '2202') row.frozen = r.balance;
      else if (r.accountCode === '2205') row.prepayment = r.balance;
      row.ledgerDerived = row.available + row.frozen + row.prepayment;
      users.set(key, row);
    } else {
      others.push({
        id: `${r.accountCode}|${r.ownerId}|${r.currency}`,
        ownerType: String(r.ownerType),
        ownerId: r.ownerId,
        ownerName: r.accountCode,
        currency: r.currency,
        available: r.balance,
        frozen: 0,
        prepayment: 0,
        ledgerDerived: r.balance,
        diff: 0,
        syncedAt: new Date().toISOString(),
      });
    }
  }
  return [...users.values(), ...others];
}

export async function getBalanceProjections(
  q: FinanceListQuery = {},
): Promise<PagedResult<FinBalanceProjectionDto>> {
  if (!isMock()) {
    const pageSize = 200;
    const rows: SubAccountBalanceRow[] = [];
    let total = Number.POSITIVE_INFINITY;
    for (
      let skip = 0;
      skip < 20 * pageSize && rows.length < total;
      skip += pageSize
    ) {
      const page = await liveGet<Partial<PagedResult<SubAccountBalanceRow>>>(
        API.balanceProjection,
        { ...q, SkipCount: skip, MaxResultCount: pageSize },
      );
      const items = page.items ?? [];
      rows.push(...items);
      total = page.totalCount ?? rows.length;
      if (items.length < pageSize) break;
    }
    let list = aggregateBalanceRows(rows);
    if (q.filter) {
      const f = q.filter.toLowerCase();
      list = list.filter(
        (x) =>
          (x.ownerName || '').toLowerCase().includes(f) ||
          x.ownerId.toLowerCase().includes(f),
      );
    }
    return pageOf(list, q);
  }
  let list = mockBalances;
  if (q.agentId) list = list.filter((x) => x.agentId === q.agentId);
  if (q.filter) {
    const f = q.filter.toLowerCase();
    list = list.filter(
      (x) =>
        (x.ownerName || '').toLowerCase().includes(f) || x.ownerId.includes(f),
    );
  }
  return pageOf(list, q);
}

function readDemoGrid<T extends { id: string }>(
  rows: readonly T[],
  input: GridQuery,
  searchable: readonly (keyof T)[],
  scope: string,
) {
  type Value = string | boolean | number | null | undefined;
  const cell = (row: T, key: string) => (row as Record<string, Value>)[key];
  const compare = (a: Value, b: Value) =>
    typeof a === 'number' || typeof b === 'number'
      ? Number(a) - Number(b)
      : String(a ?? '').localeCompare(String(b ?? ''), 'zh-CN', {
          numeric: true,
          sensitivity: 'base',
        });
  const params = new URLSearchParams(scope);
  const term = input.keyword?.trim().toLowerCase();
  const matchScope = (row: T) => {
    for (const [key, value] of params) {
      if (key === 'includeDemo') {
        if (value === 'false' && cell(row, 'excludedDemo') === false)
          return false;
      } else if (key === 'startTime' || key === 'endTime') {
        const date = String(cell(row, 'creationTime') ?? '');
        if (key === 'startTime' ? date < value : date >= value) return false;
      } else if (
        !value
          .split(',')
          .includes(String(cell(row, key === 'voucherId' ? 'id' : key) ?? ''))
      )
        return false;
    }
    return true;
  };
  const items = rows.filter(
    (row) =>
      matchScope(row) &&
      (!term ||
        searchable.some((key) =>
          String(row[key] ?? '')
            .toLowerCase()
            .includes(term),
        )) &&
      input.filters.every((group) => {
        const raw = cell(row, group.field);
        if (raw == null) return false;
        const values = group.conditions.map((condition) => {
          const a = String(raw).toLowerCase(),
            b = condition.value.toLowerCase();
          const date = /^\d{4}-\d{2}-\d{2}$/.test(b) ? a.slice(0, 10) : raw;
          const order = compare(date, condition.value);
          switch (condition.op) {
            case 'contains':
              return a.includes(b);
            case 'notContains':
              return !a.includes(b);
            case 'startsWith':
              return a.startsWith(b);
            case 'endsWith':
              return a.endsWith(b);
            case 'eq':
              return order === 0;
            case 'ne':
              return order !== 0;
            case 'lt':
              return order < 0;
            case 'lte':
              return order <= 0;
            case 'gt':
              return order > 0;
            case 'gte':
              return order >= 0;
            case 'between':
              return order >= 0 && compare(date, condition.valueTo) <= 0;
            default:
              return false;
          }
        });
        return group.join === 'or'
          ? values.some(Boolean)
          : values.every(Boolean);
      }),
  );
  if (input.sort.length)
    items.sort((a, b) => {
      for (const sort of input.sort) {
        const order = compare(cell(a, sort.field), cell(b, sort.field));
        if (order) return sort.direction === 'desc' ? -order : order;
      }
      return a.id.localeCompare(b.id);
    });
  return {
    totalCount: items.length,
    items: items.slice(input.skipCount, input.skipCount + input.maxResultCount),
  };
}

export const financeGridQueries = {
  accounts: mappedFinanceGrid(
    API.account,
    (row) => normalizeAccount(row as unknown as FinAccountDto),
    () => mockAccounts,
    ['code', 'name', 'type', 'normalSide'],
  ),
  vouchers: mappedFinanceGrid(
    API.voucher,
    fromLiveVoucher,
    () => mockVouchers,
    [
      'id',
      'voucherNo',
      'userId',
      'bizRefId',
      'bizType',
      'phase',
      'status',
      'agentId',
      'summary',
    ],
  ),
  adjustments: mappedFinanceGrid(
    API.manualAdjust,
    fromLiveAdjust,
    () => mockAdjusts,
    ['id', 'adjustNo', 'applicantId', 'summary', 'status', 'rejectReason'],
  ),
  reconciles: mappedFinanceGrid(
    API.reconcileRun,
    fromLiveReconcile,
    () => mockReconciles,
    ['type', 'status'],
  ),
};

export const demoLedgerLists = {
  balances: (input: GridQuery, scope: string) =>
    readDemoGrid(
      mockBalances.map((row) => ({
        ...row,
        isUser: row.ownerType === 'User',
        userDisplayName: row.ownerType === 'User' ? row.ownerName : null,
        ownerName: row.ownerType === 'User' ? undefined : row.ownerName,
        available: String(row.available),
        frozen: String(row.frozen),
        prepayment: String(row.prepayment),
        ledgerDerived: String(row.ledgerDerived),
      })),
      input,
      ['ownerId', 'ownerName', 'currency'],
      scope,
    ),
  bizDocs: (input: GridQuery, scope: string) =>
    readDemoGrid(
      mockBizDocs,
      input,
      ['id', 'bizRefId', 'bizType', 'phase', 'status', 'agentId'],
      scope,
    ),
};

function mappedFinanceGrid<T extends { id: string }>(
  route: string,
  map: (row: Record<string, unknown>) => T,
  demo: () => T[],
  searchable: readonly (keyof T)[],
) {
  return async (input: GridQuery, signal: AbortSignal, scope = '') => {
    if (isMock()) return readDemoGrid(demo(), input, searchable, scope);
    const page = await postGridQuery<Record<string, unknown>>(
      `${route}/query${scope}`,
      input,
      signal,
    );
    return { ...page, items: page.items.map(map) };
  };
}

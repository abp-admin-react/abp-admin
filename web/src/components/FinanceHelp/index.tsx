import { pageBreadcrumb } from '@/components/PageHelp';

export type FinanceHelpPage =
  | 'A1'
  | 'A2'
  | 'A2b'
  | 'A3'
  | 'A4'
  | 'A5'
  | 'A6'
  | 'A7';

export const financeHelp: Record<FinanceHelpPage, string> = {
  A1: '查看当天资金进出、借贷是否平衡和已确认收入。差异批次包含历史记录，可到「账务对账」逐项核查。',
  A2: '按层级维护记账科目。系统科目不可修改，已记账的科目只能停用，不能删除或更改类型和方向。',
  A2b: '核对各类业务自动记账时使用的借方和贷方科目。这里仅供查看。',
  A3: '核对凭证的借贷明细。记错的凭证可红冲，补记或更正分录需提交账簿调账申请。调整用户可用余额请到「余额调整审批」。',
  A4: '按月查看记账期间。这里仅供查询，不能办理月结。',
  A5: '核对指定期间的借贷合计、分录和账户余额，按批次查看差异。默认排除演示单据。',
  A6: '按业务类型和单号追溯凭证来源，点击「查看会计凭证」核对明细。代理只能查看自己的单据。',
  A7: '按归属和币种查看账面可用、冻结和预收余额。核对结果可在「账务对账」中查看。',
};

export function financeHelpHeader(page: FinanceHelpPage, label: string) {
  return {
    title: false as const,
    breadcrumb: pageBreadcrumb('会计与对账', label, financeHelp[page]),
  };
}

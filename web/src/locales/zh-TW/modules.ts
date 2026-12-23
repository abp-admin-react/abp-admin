import type english from '../en-US/modules';

export default {
  'pages.modules.title': '模組管理',
  'pages.modules.platform': '平台管理',
  'pages.modules.help':
    '查看模組的啟用狀態和相依關係。啟停前可先預覽受影響的功能。',
  'pages.modules.name.Orders': '訂單',
  'pages.modules.name.Collection': '收款',
  'pages.modules.name.Chain': '鏈上充提',
  'pages.modules.name.Finance': '財務工作區',
  'pages.modules.column.module': '模組',
  'pages.modules.column.status': '狀態',
  'pages.modules.column.dependencies': '相依模組',
  'pages.modules.column.actions': '操作',
  'pages.modules.status.pending': '待初始化',
  'pages.modules.status.enabled': '已啟用',
  'pages.modules.status.disabled': '停止受理',
  'pages.modules.configure': '設定',
  'pages.modules.configureLabel': '設定{module}',
  'pages.modules.history': '歷史紀錄',
  'pages.modules.historyLabel': '查看{module}歷史紀錄',
  'pages.modules.enable': '啟用',
  'pages.modules.disable': '停用',
  'pages.modules.enableTitle': '啟用{module}',
  'pages.modules.disableTitle': '停用{module}',
  'pages.modules.confirm': '確認',
  'pages.modules.cancel': '取消',
  'pages.modules.close': '關閉',
  'pages.modules.retry': '重試',
  'pages.modules.fetchError': '無法載入模組狀態',
  'pages.modules.uninitialized': '部署模組尚未初始化',
  'pages.modules.previewError': '無法預覽狀態變更，已重新載入模組狀態。',
  'pages.modules.updateSuccess': '模組狀態已更新',
  'pages.modules.updateError': '無法更新模組狀態。請確認最新狀態後重試。',
  'pages.modules.blocked': '目前無法停用',
  'pages.modules.blockedBy': '請先處理仍相依於此模組的啟用項目：{modules}',
  'pages.modules.suspension.Orders':
    '停止建立訂單、產生新報價和發起新支付。已發起的支付和訂單後續處理繼續。',
  'pages.modules.suspension.Collection':
    '停止建立新收款和首次餘額扣款。已發起的支付可繼續查單、接收回呼和退款。',
  'pages.modules.suspension.Chain':
    '停止產生新充值地址和受理新提現。既有地址入帳、已提交提現和歸集繼續處理。',
  'pages.modules.suspension.Finance':
    '停止建立和提交人工帳簿調帳。已受理事項和整合過帳繼續依既有規則處理。',
} satisfies Record<keyof typeof english, string>;

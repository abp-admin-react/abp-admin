import {
  ModalForm,
  type ProColumns,
  type ProFormInstance,
  ProFormSelect,
  ProFormText,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import { App, Button, Popconfirm, Switch, Tag, Tooltip } from 'antd';
import { useRef, useState } from 'react';
import {
  type AccountOp,
  accountErrorText,
  accountInvalidFields,
  canDeleteAccount,
  canEditAccount,
  createAccount,
  deleteAccount,
  type FinAccountDto,
  type FinAccountInput,
  financeGridQueries,
  getAccounts,
  setAccountActive,
  updateAccount,
} from '@/abp/finance';
import { FinanceStateView, useFinanceLoad } from '@/components/FinanceState';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

const TYPE_OPTIONS = [
  { value: 'Asset', label: '资产' },
  { value: 'Liability', label: '负债' },
  { value: 'Equity', label: '权益' },
  { value: 'Income', label: '收入' },
  { value: 'Expense', label: '费用' },
];
const SIDE_OPTIONS = [
  { value: 'Debit', label: '借' },
  { value: 'Credit', label: '贷' },
];

export function FinanceAccounts() {
  const { message } = App.useApp();
  const access = useAccess();
  const canWrite = !!access.canManageFinanceAccounts;
  const formRef = useRef<ProFormInstance>(undefined);
  const load = useFinanceLoad();
  const [editing, setEditing] = useState<FinAccountDto | null>(null);
  const [open, setOpen] = useState(false);

  const showError = (e: unknown, op: AccountOp, selfId?: string) => {
    const fields = accountInvalidFields(e);
    if (fields.length && formRef.current) {
      formRef.current.setFields(
        fields.map((name) => ({ name, errors: ['请填写此项'] })),
      );
      return;
    }
    message.error(accountErrorText(e, op, selfId) ?? '请填写必填项');
  };

  const accountsColumns: ProColumns<FinAccountDto>[] = [
    { sorter: true, title: '编码', dataIndex: 'code', width: 100 },
    { sorter: true, title: '名称', dataIndex: 'name', width: 160 },
    {
      sorter: true,
      title: '类型',
      dataIndex: 'type',
      width: 100,
      valueEnum: Object.fromEntries(
        TYPE_OPTIONS.map((o) => [o.value, { text: o.label }]),
      ),
    },
    {
      sorter: true,
      title: '方向',
      dataIndex: 'normalSide',
      width: 80,
      render: (_, r) => (r.normalSide === 'Credit' ? '贷' : '借'),
    },
    {
      sorter: true,
      title: '系统',
      dataIndex: 'isSystem',
      width: 80,
      render: (_, r) => (r.isSystem ? <Tag>系统</Tag> : '-'),
    },
    {
      sorter: true,
      title: '启用',
      dataIndex: 'enabled',
      width: 80,
      render: (_, r) =>
        !canWrite || r.isSystem ? (
          <Tag color={r.enabled ? 'success' : 'default'}>
            {r.enabled ? '启用' : '停用'}
          </Tag>
        ) : (
          <Switch
            checked={!!r.enabled}
            checkedChildren="启用"
            unCheckedChildren="停用"
            onChange={async (v) => {
              try {
                await setAccountActive(r.id, v);
                message.success(v ? '已启用' : '已停用');
                accountsGrid.refresh();
              } catch (e) {
                showError(e, 'toggle');
              }
            }}
          />
        ),
    },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      width: 160,
      render: (_, r) => {
        if (!canWrite) return [];
        if (!canEditAccount(r)) {
          return [
            <Tooltip key="ro" title="系统科目不能修改或删除">
              <span style={{ color: '#999' }}>只读</span>
            </Tooltip>,
          ];
        }
        const acts = [
          <Button
            type="link"
            size="small"
            style={{ paddingInline: 0 }}
            key="edit"
            onClick={() => {
              setEditing(r);
              setOpen(true);
            }}
          >
            编辑
          </Button>,
        ];
        acts.push(
          canDeleteAccount(r) ? (
            <Popconfirm
              key="del"
              title={`确认删除科目 ${r.code}？`}
              onConfirm={async () => {
                try {
                  await deleteAccount(r.id);
                  message.success('已删除');
                  accountsGrid.refresh();
                } catch (e) {
                  showError(e, 'delete');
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
            </Popconfirm>
          ) : (
            <Tooltip key="del" title="已有记账记录，不能删除，可以停用">
              <span style={{ color: '#999' }}>删除</span>
            </Tooltip>
          ),
        );
        return acts;
      },
    },
  ];
  const accountsGrid = useProQuery<FinAccountDto>(financeGridQueries.accounts, {
    name: '会计科目',
    remember: true,
    columns: accountsColumns,
    kinds: { enabled: 'boolean', isSystem: 'boolean' },
  });
  return (
    <FinanceStateView
      state={load.state}
      errorText={load.errorText}
      onRetry={load.retry}
    >
      <div className="admin-table-toolbar">
        {accountsGrid.searchBox}
        {canWrite && (
          <Button
            type="primary"
            onClick={() => {
              setEditing(null);
              setOpen(true);
            }}
          >
            新建科目
          </Button>
        )}
      </div>
      <ProTable<FinAccountDto>
        {...listDefaults}
        aria-label="会计科目"
        rowKey="id"
        columns={accountsColumns}
        {...accountsGrid.queryProps}
        key={load.nonce}
      />
      <ModalForm<FinAccountInput>
        title={editing ? '编辑科目' : '新建科目'}
        open={open}
        onOpenChange={setOpen}
        formRef={formRef}
        initialValues={editing ?? { type: 'Asset', normalSide: 'Debit' }}
        modalProps={{ destroyOnHidden: true }}
        onFinish={async (values) => {
          try {
            if (editing) {
              await updateAccount(editing.id, values);
              message.success('已保存');
            } else {
              await createAccount(values);
              message.success('已创建');
            }
            accountsGrid.refresh();
            return true;
          } catch (e) {
            showError(e, editing ? 'update' : 'create', editing?.id);
            return false;
          }
        }}
      >
        <ProFormText
          name="code"
          label="编码"
          disabled={!!editing?.hasEntries}
        />
        <ProFormText name="name" label="名称" />
        <ProFormSelect
          name="type"
          label="类型"
          options={TYPE_OPTIONS}
          disabled={!!editing?.hasEntries}
        />
        <ProFormSelect
          name="normalSide"
          label="方向"
          options={SIDE_OPTIONS}
          disabled={!!editing?.hasEntries}
        />
        <ProFormSelect
          name="parentId"
          label="上级科目（可空）"
          allowClear
          showSearch
          request={async () => {
            const res = await getAccounts({ maxResultCount: 1000 });
            return res.items.map((a) => ({
              value: a.id,
              label: `${a.code} ${a.name}`,
            }));
          }}
        />
      </ModalForm>
    </FinanceStateView>
  );
}

import {
  Alert,
  App,
  Button,
  Form,
  Modal,
  Radio,
  Select,
  Spin,
  Switch,
} from 'antd';
import type { DataNode } from 'antd/es/tree';
import { useEffect, useState } from 'react';
import {
  DataScopePurpose,
  DataScopeType,
  DataScopeTypeLabels,
  getRoleDataScopeByRoleName,
  saveRoleDataScope,
} from '@/abp/dataScope';
import {
  getOrganizationUnits,
  type OrganizationUnitDto,
} from '@/abp/identityAdmin';
import TreePanel from '@/components/TreePanel';
import { isNotFound } from '@/requestErrorConfig';

type DataScopeModalProps = {
  open: boolean;
  title: string;
  roleName?: string;
  allowEmployee?: boolean;
  onSaved?: (roleName: string) => void;
  onClose: () => void;
};

const employeeScopeLabels: Record<DataScopeType, string> = {
  [DataScopeType.All]: '全部员工',
  [DataScopeType.CurrentOuAndChildren]: '本部门及下级',
  [DataScopeType.CurrentOu]: '本部门',
  [DataScopeType.Custom]: '指定部门',
  [DataScopeType.SelfOnly]: '仅本人',
};

function buildOuTree(items: OrganizationUnitDto[]): DataNode[] {
  const nodes = new Map<string, DataNode>();
  for (const item of items) {
    if (!item.id) continue;
    nodes.set(item.id, {
      key: item.id,
      title: item.displayName,
      children: [],
    });
  }

  const roots: DataNode[] = [];
  for (const item of items) {
    if (!item.id) continue;
    const node = nodes.get(item.id);
    if (!node) continue;
    const parent = item.parentId ? nodes.get(item.parentId) : undefined;
    if (parent) {
      parent.children = parent.children || [];
      parent.children.push(node);
    } else {
      roots.push(node);
    }
  }
  return roots;
}

export default function DataScopeModal(props: DataScopeModalProps) {
  if (!props.open || !props.roleName) return null;
  return (
    <ScopeEditor key={props.roleName} {...props} roleName={props.roleName} />
  );
}

function ScopeEditor({
  title,
  roleName,
  allowEmployee,
  onSaved,
  onClose,
}: DataScopeModalProps & { roleName: string }) {
  const { message } = App.useApp();
  const [form] = Form.useForm<{ scopeType: DataScopeType }>();
  const [purpose, setPurpose] = useState(DataScopePurpose.Business);
  const employee = purpose === DataScopePurpose.Employee;
  const [loadedPurpose, setLoadedPurpose] = useState<DataScopePurpose>();
  const loading = loadedPurpose !== purpose;
  const [saving, setSaving] = useState(false);
  const [unconfigured, setUnconfigured] = useState(false);
  const [ouTree, setOuTree] = useState<DataNode[] | null>();
  const [ouParentLinked, setOuParentLinked] = useState(false);
  const scopeType = Form.useWatch('scopeType', form);
  const [checkedOuIds, setCheckedOuIds] = useState<string[]>([]);

  const isCustom = !loading && scopeType === DataScopeType.Custom;
  const canSave = !loading && !saving && (!isCustom || !!ouTree?.length);

  useEffect(() => {
    if (!isCustom || ouTree !== undefined) return;
    let cancelled = false;
    getOrganizationUnits()
      .then((items) => {
        if (!cancelled) {
          setOuTree(buildOuTree(items || []));
        }
      })
      .catch(() => {
        if (!cancelled) setOuTree(null);
      });
    return () => {
      cancelled = true;
    };
  }, [isCustom, ouTree]);

  useEffect(() => {
    form.resetFields();
    setLoadedPurpose(undefined);
    setUnconfigured(false);
    setOuParentLinked(false);
    setCheckedOuIds([]);
    let cancelled = false;
    getRoleDataScopeByRoleName(roleName, allowEmployee ? purpose : undefined)
      .then((data) => {
        if (cancelled) return;
        setCheckedOuIds(data.customOrganizationUnitIds || []);
        form.setFieldsValue({ scopeType: data.scopeType });
        setLoadedPurpose(purpose);
      })
      .catch((err) => {
        if (cancelled) return;
        if (isNotFound(err)) {
          setUnconfigured(true);
          setLoadedPurpose(purpose);
          return;
        }
        message.error('读取数据范围失败，请重试');
        onClose();
      });
    return () => {
      cancelled = true;
    };
  }, [roleName, purpose, allowEmployee, form]);

  const save = async () => {
    if (!canSave) {
      return;
    }
    const values = await form.validateFields().catch(() => undefined);
    if (!values) return;
    if (
      values.scopeType === DataScopeType.Custom &&
      checkedOuIds.length === 0
    ) {
      message.error('请选择至少一个部门');
      return;
    }
    setSaving(true);
    try {
      await saveRoleDataScope({
        roleName,
        ...(allowEmployee && { purpose }),
        scopeType: values.scopeType,
        customOrganizationUnitIds:
          values.scopeType === DataScopeType.Custom ? checkedOuIds : [],
      });
      message.success('数据范围已保存');
      onSaved?.(roleName);
      onClose();
    } catch {
      message.error('保存数据范围失败');
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal
      title={title}
      open
      onCancel={onClose}
      onOk={save}
      confirmLoading={saving}
      okButtonProps={{ disabled: !canSave }}
      width={560}
    >
      {allowEmployee && (
        <Form.Item label="用途" extra="每次只保存当前用途，切换前请先保存。">
          <Radio.Group
            aria-label="用途"
            disabled={saving}
            value={purpose}
            onChange={(event) => setPurpose(event.target.value)}
            optionType="button"
            options={[
              { value: DataScopePurpose.Business, label: '业务' },
              { value: DataScopePurpose.Employee, label: '员工' },
            ]}
          />
        </Form.Item>
      )}
      <Spin spinning={loading}>
        {!loading && (unconfigured || employee) && (
          <Alert
            type={unconfigured ? 'warning' : 'info'}
            showIcon
            style={{ marginBottom: 16 }}
            title={unconfigured ? '该角色尚未配置数据范围' : '员工名单'}
            description={
              employee
                ? '角色须有员工查询权。未配置范围时仅限本人，已选部门但无人匹配时为空。明文、安全信息、编辑和导出分别按授予该权限的角色范围生效。'
                : '仅影响已接入数据范围的业务数据。未配置且没有其他角色授予范围时，普通成员看不到这些数据。请选择范围后保存。'
            }
          />
        )}
        <Form form={form} layout="vertical" disabled={loading || saving}>
          <Form.Item
            name="scopeType"
            label="数据范围类型"
            rules={[{ required: true, message: '请选择数据范围类型' }]}
          >
            <Select
              placeholder="请选择数据范围类型"
              options={Object.entries(
                employee ? employeeScopeLabels : DataScopeTypeLabels,
              ).map(([value, label]) => ({
                value: Number(value) as DataScopeType,
                label,
              }))}
            />
          </Form.Item>
          {isCustom && ouTree === undefined && (
            <Spin aria-label="正在加载部门" />
          )}
          {isCustom && ouTree === null && (
            <Alert
              type="error"
              title="加载部门失败"
              action={
                <Button size="small" onClick={() => setOuTree(undefined)}>
                  重试
                </Button>
              }
            />
          )}
          {isCustom && ouTree?.length === 0 && (
            <Alert type="info" title="暂无可选部门，请选择其他范围。" />
          )}
          {isCustom && !!ouTree?.length && (
            <Form.Item
              label={employee ? '指定部门' : '自定义组织单元'}
              extra={
                employee
                  ? '只包含勾选的部门。需要下级部门时，请一并勾选。'
                  : undefined
              }
              required
              validateStatus={checkedOuIds.length === 0 ? 'error' : undefined}
              help={
                checkedOuIds.length === 0 ? '请选择至少一个部门' : undefined
              }
            >
              <TreePanel
                checkable
                checkStrictly={!ouParentLinked}
                expandAllOnDataReady
                height={300}
                treeData={ouTree}
                checkedKeys={checkedOuIds}
                onCheck={(keys) => setCheckedOuIds(keys.map(String))}
                onCheckAll={(allKeys) => setCheckedOuIds(allKeys.map(String))}
                onClearAll={() => setCheckedOuIds([])}
                toolbarExtra={
                  <span style={{ fontSize: 12, whiteSpace: 'nowrap' }}>
                    父子联动{' '}
                    <Switch
                      size="small"
                      checked={ouParentLinked}
                      onChange={setOuParentLinked}
                    />
                  </span>
                }
              />
            </Form.Item>
          )}
        </Form>
      </Spin>
    </Modal>
  );
}

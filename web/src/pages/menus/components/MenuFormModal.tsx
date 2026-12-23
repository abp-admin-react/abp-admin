import {
  ModalForm,
  ProFormDependency,
  ProFormDigit,
  ProFormSelect,
  ProFormSwitch,
  ProFormText,
  ProFormTreeSelect,
} from '@ant-design/pro-components';
import {
  App,
  Button,
  Col,
  Form,
  Popover,
  Radio,
  Row,
  Tooltip,
  Typography,
} from 'antd';
import type React from 'react';
import { useMemo, useState } from 'react';
import { menuIconNames, toMenuIcon } from '@/abp/menuIcons';
import {
  createMenu,
  MENU_TYPE,
  type MenuCreateDto,
  type MenuSession,
  updateMenu,
} from '@/abp/menus';
import { isNotFound } from '@/requestErrorConfig';
import { routeRegistry } from '../routeRegistry';
import { MenuConditions } from './MenuConditions';
import type {
  MenuEditTarget,
  MenuFormValues,
  TreeSelectNode,
} from './menuTypes';

type MenuFormModalProps = {
  context: MenuSession;
  target: MenuEditTarget | undefined;
  menuTreeData: TreeSelectNode[];
  permissionTreeData: TreeSelectNode[];
  labels: ReadonlyMap<string, string>;
  disabledBranches: ReadonlyMap<string, string>;
  onChooseButton?: () => void;
  onClose: () => void;
  onSaved: (action: '创建' | '更新') => void;
};

function canSelectParent(items: TreeSelectNode[], id: string): boolean {
  return items.some((item) =>
    item.value === id ? !item.disabled : canSelectParent(item.children, id),
  );
}

type IconPickerProps = {
  value?: string;
  onChange?: (value: string | null) => void;
};

function IconPicker({ value, onChange }: IconPickerProps) {
  const [open, setOpen] = useState(false);
  return (
    <Popover
      open={open}
      onOpenChange={setOpen}
      trigger="click"
      placement="bottomLeft"
      styles={{ content: { padding: 8 } }}
      content={
        <div
          style={{
            display: 'grid',
            gridTemplateColumns: 'repeat(8, 32px)',
            gap: 4,
          }}
        >
          {menuIconNames.map((name) => (
            <Tooltip key={name} title={name}>
              <Button
                aria-label={name}
                type={value === name ? 'primary' : 'text'}
                icon={toMenuIcon(name)}
                onClick={() => {
                  onChange?.(value === name ? null : name);
                  setOpen(false);
                }}
                style={{
                  width: 32,
                  height: 32,
                  display: 'inline-flex',
                  alignItems: 'center',
                  justifyContent: 'center',
                  padding: 0,
                }}
              />
            </Tooltip>
          ))}
        </div>
      }
    >
      <Button
        aria-label={value ? `更换图标 ${value}` : '选择图标'}
        style={{
          width: '100%',
          display: 'inline-flex',
          alignItems: 'center',
          justifyContent: 'flex-start',
        }}
      >
        {value ? (
          toMenuIcon(value)
        ) : (
          <span style={{ color: 'rgba(0,0,0,0.25)' }}>选择图标</span>
        )}
      </Button>
    </Popover>
  );
}

const MenuFormModal: React.FC<MenuFormModalProps> = ({
  target,
  context,
  menuTreeData,
  permissionTreeData,
  labels,
  disabledBranches,
  onChooseButton,
  onClose,
  onSaved,
}) => {
  const { message } = App.useApp();
  const node = target?.mode === 'edit' ? target.node : undefined;
  const copy = target?.mode === 'create' ? target.copyOf : undefined;
  const any = node?.anyPermissionNames ?? [];

  const initialValues = useMemo<MenuFormValues | undefined>(() => {
    if (!target) return undefined;
    if (target.mode === 'create') {
      if (target.copyOf) {
        const source = target.copyOf;
        return {
          parentId:
            source.parentId && canSelectParent(menuTreeData, source.parentId)
              ? source.parentId
              : null,
          type: source.type,
          title: '',
          icon: source.icon ?? undefined,
          orderNo: source.orderNo,
          isHide: source.isHide,
          isEnabled: false,
        };
      }
      return {
        parentId:
          target.parent?.type === MENU_TYPE.Catalog ? target.parent.id : null,
        type: target.type ?? MENU_TYPE.Menu,
        title: '',
        orderNo: 100,
        isHide: false,
        isEnabled: true,
      };
    }
    const node = target.node;
    return {
      parentId: node.parentId ?? null,
      type: node.type,
      title: node.title,
      name: node.name ?? undefined,
      path: node.type === MENU_TYPE.Menu ? (node.path ?? undefined) : undefined,
      icon: node.icon ?? undefined,
      orderNo: node.orderNo,
      permissionName: node.permissionName ?? undefined,
      isHide: node.isHide,
      isEnabled: node.isEnabled,
      remark: node.remark ?? undefined,
    };
  }, [target, menuTreeData]);

  const submitForm = async (values: MenuFormValues) => {
    const payload: MenuCreateDto = {
      parentId: values.parentId ?? null,
      type: values.type,
      title: values.title,
      name: values.name ?? null,
      path:
        values.type === MENU_TYPE.Menu
          ? (values.path ?? null)
          : node?.type === MENU_TYPE.Catalog
            ? (node.path ?? null)
            : null,
      icon: values.icon ?? null,
      orderNo: values.orderNo,
      permissionName: values.permissionName ?? null,
      isHide: values.isHide,
      isEnabled: values.isEnabled,
      remark: values.remark ?? null,
    };
    try {
      if (node) {
        await updateMenu(
          node.id,
          {
            ...payload,
            concurrencyStamp: node.concurrencyStamp ?? null,
          },
          context,
        );
      } else {
        await createMenu(payload, context);
      }
    } catch (error) {
      if (!isNotFound(error)) throw error;
      message.error('菜单或上级已不存在，请刷新后重试');
      return false;
    }
    onClose();
    onSaved(node ? '更新' : '创建');
    return true;
  };

  return (
    <ModalForm<MenuFormValues>
      title={
        target?.mode === 'edit'
          ? `编辑菜单 · ${target.node.title}`
          : copy
            ? `复制菜单 · ${copy.title}`
            : '新增菜单'
      }
      width={704}
      open={!!target}
      initialValues={initialValues}
      key={
        node?.id ??
        (copy
          ? `copy-${copy.id}`
          : `create-${initialValues?.type}-${initialValues?.parentId}`)
      }
      grid
      layout="horizontal"
      labelCol={{ flex: '0 0 94px' }}
      wrapperCol={{ flex: '1' }}
      modalProps={{
        destroyOnHidden: true,
        onCancel: onClose,
        centered: true,
        styles: {
          body: {
            maxHeight: 'calc(100dvh - 170px)',
            overflowY: 'auto',
            overflowX: 'hidden',
            paddingInlineEnd: 4,
          },
        },
        okText: '保存菜单',
      }}
      onFinish={submitForm}
    >
      {copy && (
        <Col span={24}>
          <Typography.Paragraph type="secondary">
            新菜单默认停用，路由和权限需重新选择。
          </Typography.Paragraph>
        </Col>
      )}
      <ProFormTreeSelect
        name="parentId"
        label="上级目录"
        placeholder="顶级"
        allowClear
        colProps={{ span: 24 }}
        fieldProps={{
          treeData: menuTreeData,
          treeDefaultExpandAll: true,
          treeLine: true,
          showSearch: true,
          treeNodeFilterProp: 'title',
        }}
      />
      <Col span={24}>
        <Form.Item
          name="type"
          label="菜单类型"
          rules={[{ required: true }]}
          getValueFromEvent={(event) => {
            if (event.target.value === 'button') {
              onChooseButton?.();
              return initialValues?.type;
            }
            return event.target.value;
          }}
        >
          <Radio.Group>
            <Radio value={MENU_TYPE.Catalog}>目录</Radio>
            <Radio
              value={MENU_TYPE.Menu}
              disabled={
                node?.type === MENU_TYPE.Catalog && node.children.length > 0
              }
            >
              菜单
            </Radio>
            {onChooseButton && target?.mode === 'create' && !copy && (
              <Radio value="button">按钮</Radio>
            )}
          </Radio.Group>
        </Form.Item>
      </Col>
      <ProFormText
        name="title"
        label="菜单名称"
        placeholder="请输入名称"
        colProps={{ xs: 24, sm: 12 }}
        rules={[{ required: true, whitespace: true, message: '请输入名称' }]}
        fieldProps={{ maxLength: 64 }}
      />
      <Col xs={24} sm={12}>
        <Form.Item name="icon" label="图标">
          <IconPicker />
        </Form.Item>
      </Col>
      <ProFormDependency name={['type']}>
        {({ type }) =>
          type === MENU_TYPE.Menu ? (
            <ProFormSelect
              name="path"
              label="路由地址"
              placeholder="搜索页面名称或路由"
              colProps={{ span: 24 }}
              rules={[{ required: true, message: '请选择路由地址' }]}
              fieldProps={{ showSearch: true, optionFilterProp: 'label' }}
              options={routeRegistry.map((item) => ({
                value: item.path,
                label: `${[item.parent, item.title].filter(Boolean).join(' / ')}（${item.path}）`,
              }))}
            />
          ) : null
        }
      </ProFormDependency>
      <ProFormDigit
        name="orderNo"
        label="排序"
        min={0}
        max={9999}
        colProps={{ xs: 24, sm: 12 }}
        fieldProps={{ precision: 0 }}
        rules={[{ required: true, message: '请输入排序值' }]}
      />
      <ProFormSwitch
        name="isEnabled"
        label="启用"
        colProps={{ xs: 24, sm: 12 }}
      />
      <ProFormDependency
        name={[
          'permissionName',
          'isEnabled',
          'isHide',
          'type',
          'parentId',
          'path',
        ]}
      >
        {({ permissionName, isEnabled, isHide, type, parentId, path }) => {
          const status = !isEnabled
            ? '此项和所有子菜单都不会显示。'
            : disabledBranches.has(parentId)
              ? `上级「${disabledBranches.get(parentId)}」停用，此项和子菜单均不显示。`
              : isHide
                ? '此项隐藏，符合条件的子菜单可上移显示。'
                : undefined;
          const removed = node?.permissionName && !permissionName;
          const routeChanged =
            node?.type === MENU_TYPE.Menu &&
            (type !== MENU_TYPE.Menu || (path && node.path !== path));
          if (!status && !removed && !routeChanged) return null;
          return (
            <Col span={24} style={{ marginBlockEnd: 12 }} aria-live="polite">
              {status && (
                <div>
                  <Typography.Text type="secondary">{status}</Typography.Text>
                </div>
              )}
              {removed && (
                <div>
                  <Typography.Text type="warning">
                    移除必需权限可能扩大菜单的显示范围。
                  </Typography.Text>
                </div>
              )}
              {routeChanged && (
                <div>
                  <Typography.Text type="warning">
                    更改页面将重置按钮配置，角色授权不变。
                  </Typography.Text>
                </div>
              )}
            </Col>
          );
        }}
      </ProFormDependency>
      <Col span={24}>
        <details>
          <summary style={{ cursor: 'pointer', marginBlockEnd: 12 }}>
            更多设置
            <ProFormDependency name={['permissionName']}>
              {({ permissionName }) => (
                <Typography.Text type="secondary">
                  {permissionName || any.length ? ' · 已设置侧栏权限' : ''}
                </Typography.Text>
              )}
            </ProFormDependency>
          </summary>
          <Row>
            <ProFormTreeSelect
              name="permissionName"
              label="必需权限"
              tooltip="仅限制侧栏显示，不修改角色授权。"
              placeholder="可选，搜索权限名称或标识"
              allowClear
              colProps={{ span: 24 }}
              fieldProps={{
                treeData: permissionTreeData,
                showSearch: true,
                treeNodeFilterProp: 'title',
                treeDefaultExpandAll: true,
                treeLine: true,
              }}
            />
            <ProFormDependency name={['type', 'permissionName', 'path']}>
              {({ type, permissionName, path }) => (
                <Col span={24}>
                  <section aria-label="侧栏显示预览" aria-live="polite">
                    {any.length > 0 && (
                      <Form.Item label="模板条件" tooltip="模板条件只读。">
                        <MenuConditions
                          required={permissionName}
                          any={any}
                          labels={labels}
                        />
                      </Form.Item>
                    )}
                    {type === MENU_TYPE.Menu &&
                      path &&
                      node?.path === path &&
                      !!node?.pagePermissionNames?.length && (
                        <Form.Item label="页面按钮">
                          <details>
                            <summary style={{ cursor: 'pointer' }}>
                              查看 {node.pagePermissionNames.length} 项
                            </summary>
                            <ul
                              style={{
                                marginBlock: 0,
                                paddingInlineStart: '1.5em',
                                overflowWrap: 'anywhere',
                              }}
                            >
                              {node.pagePermissionNames.map((name) => (
                                <li key={name}>
                                  {labels.get(name)}{' '}
                                  <Typography.Text code>{name}</Typography.Text>
                                </li>
                              ))}
                            </ul>
                          </details>
                        </Form.Item>
                      )}
                  </section>
                </Col>
              )}
            </ProFormDependency>
            <ProFormSwitch
              name="isHide"
              label="隐藏此项"
              tooltip="只隐藏当前节点，符合条件的子菜单可上移显示。"
              colProps={{ xs: 24, sm: 12 }}
            />
            <ProFormText
              name="name"
              label="国际化键"
              placeholder="可选"
              fieldProps={{ maxLength: 64 }}
              colProps={{ xs: 24, sm: 12 }}
            />
            <ProFormText
              name="remark"
              label="备注"
              placeholder="可选"
              fieldProps={{ maxLength: 256 }}
              colProps={{ span: 24 }}
            />
          </Row>
        </details>
      </Col>
    </ModalForm>
  );
};

export default MenuFormModal;

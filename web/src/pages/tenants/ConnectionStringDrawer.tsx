import {
  DrawerForm,
  ProFormDependency,
  type ProFormInstance,
  ProFormList,
  ProFormSelect,
  ProFormSwitch,
  ProFormText,
} from '@ant-design/pro-components';
import { App, Button } from 'antd';
import type React from 'react';
import { useRef, useState } from 'react';
import {
  checkTenantConnectionString,
  getAvailableTenantDatabases,
  getTenantConnectionStringManagement,
  updateTenantConnectionStrings,
} from '@/abp/tenants';

const MASK = '********';

type ConnectionStringDrawerProps = {
  tenantId: string;
  tenantName?: string;
};

const ConnectionStringDrawer: React.FC<ConnectionStringDrawerProps> = ({
  tenantId,
  tenantName,
}) => {
  const { message } = App.useApp();
  const formRef = useRef<ProFormInstance>(undefined);
  const [databases, setDatabases] = useState<string[]>([]);

  const maskToEmpty = (value?: string | null) =>
    value === MASK ? '' : (value ?? '');

  const testConnection = async (value?: string) => {
    const trimmed = (value || '').trim();
    if (!trimmed || trimmed === MASK) {
      message.warning('连接串为空或为已保存的掩码值，请输入新连接串后再测试');
      return;
    }
    const hide = message.loading('正在测试连接…', 0);
    try {
      const result = await checkTenantConnectionString(tenantId, trimmed);
      if (result.isValid) {
        message.success('连接成功');
      } else {
        message.error(`连接失败：${result.errorMessage || '未知错误'}`);
      }
    } finally {
      hide();
    }
  };

  return (
    <DrawerForm
      title={`连接字符串 - ${tenantName || ''}`}
      trigger={
        <Button type="link" size="small">
          连接字符串
        </Button>
      }
      formRef={formRef}
      drawerProps={{ destroyOnHidden: true, size: 640 }}
      request={async () => {
        const [management, availableDatabases] = await Promise.all([
          getTenantConnectionStringManagement(tenantId),
          getAvailableTenantDatabases(),
        ]);
        setDatabases(availableDatabases);
        return {
          useSharedDatabase: management.useSharedDatabase,
          defaultValue: maskToEmpty(
            management.items.find((item) => item.name === 'Default')?.value,
          ),
          items: management.items
            .filter((item) => item.name !== 'Default')
            .map((item) => ({
              name: item.name,
              value: maskToEmpty(item.value),
            })),
        };
      }}
      onFinish={async (values) => {
        if (values.useSharedDatabase) {
          await updateTenantConnectionStrings(tenantId, {
            useSharedDatabase: true,
            items: [],
          });
        } else {
          const items: { name: string; value?: string }[] = [
            { name: 'Default', value: (values.defaultValue || '').trim() },
          ];
          for (const item of values.items ?? []) {
            if (item?.name) {
              items.push({
                name: item.name,
                value: (item.value || '').trim(),
              });
            }
          }
          await updateTenantConnectionStrings(tenantId, {
            useSharedDatabase: false,
            items,
          });
        }
        message.success('连接字符串已保存');
        return true;
      }}
    >
      <ProFormSwitch
        name="useSharedDatabase"
        label="使用共享数据库"
        tooltip="勾选后移除该租户的所有连接串记录，回退到 Host 数据库"
      />
      <ProFormDependency name={['useSharedDatabase']}>
        {({ useSharedDatabase }) =>
          useSharedDatabase ? null : (
            <>
              <ProFormText
                name="defaultValue"
                label="默认连接字符串"
                placeholder="留空表示保持原值"
                fieldProps={{
                  addonAfter: (
                    <a
                      onClick={() =>
                        testConnection(
                          formRef.current?.getFieldValue('defaultValue'),
                        )
                      }
                    >
                      测试连接
                    </a>
                  ),
                }}
              />
              <ProFormList
                name="items"
                label="模块特定连接字符串"
                copyIconProps={false}
                creatorButtonProps={{ creatorButtonText: '添加连接字符串' }}
                creatorRecord={() => ({ name: undefined, value: '' })}
                actionRender={(field, _action, defaultActionDom) => [
                  <a
                    key="test"
                    onClick={() =>
                      testConnection(
                        formRef.current?.getFieldValue([
                          'items',
                          field.name,
                          'value',
                        ]),
                      )
                    }
                  >
                    测试连接
                  </a>,
                  ...defaultActionDom,
                ]}
              >
                <ProFormSelect
                  name="name"
                  label="数据库"
                  rules={[{ required: true, message: '请选择数据库' }]}
                  options={databases.map((name) => ({
                    label: name,
                    value: name,
                  }))}
                />
                <ProFormText
                  name="value"
                  label="连接字符串"
                  placeholder="留空表示保持原值"
                />
              </ProFormList>
            </>
          )
        }
      </ProFormDependency>
    </DrawerForm>
  );
};

export default ConnectionStringDrawer;

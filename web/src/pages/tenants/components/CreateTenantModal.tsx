import {
  ModalForm,
  type ProFormInstance,
  ProFormSelect,
  ProFormText,
} from '@ant-design/pro-components';
import { Alert, App, Button } from 'antd';
import type React from 'react';
import { useRef, useState } from 'react';
import { createTenant } from '@/abp/tenants';
import type { CreateTenantInput } from '@/abp/types';
import { isNotFound } from '@/requestErrorConfig';
import { useTenantPackageOptions } from '../hooks/useTenantPackageOptions';

const CreateTenantModal: React.FC<{
  onSuccess: () => void;
  canApplyPackage: boolean;
  editions?: { id: string; displayName: string }[];
}> = ({ onSuccess, canApplyPackage, editions }) => {
  const { message } = App.useApp();
  const [open, setOpen] = useState(false);
  const [notice, setNotice] = useState<string>();
  const formRef = useRef<ProFormInstance<CreateTenantInput>>(undefined);
  const { options, loading, failed, search, onOpenChange, refetch } =
    useTenantPackageOptions(open && canApplyPackage);

  return (
    <ModalForm<CreateTenantInput>
      formRef={formRef}
      title="新建租户"
      trigger={<Button type="primary">新建租户</Button>}
      open={open}
      onOpenChange={(next) => {
        setNotice(undefined);
        setOpen(next);
      }}
      onValuesChange={() => setNotice(undefined)}
      modalProps={{ destroyOnHidden: true }}
      onFinish={async (values) => {
        let fieldError = false;
        try {
          await createTenant(
            {
              name: values.name,
              adminEmailAddress: values.adminEmailAddress,
              adminPassword: values.adminPassword,
              ...(editions &&
                values.editionId && { editionId: values.editionId }),
              ...(canApplyPackage &&
                values.packageId && { packageId: values.packageId }),
            },
            (errors) => {
              const [first] = errors;
              if (
                !values.packageId ||
                errors.length !== 1 ||
                !first?.message ||
                first.members?.length !== 1 ||
                first.members[0] !== 'packageId' ||
                !formRef.current
              )
                return false;
              formRef.current.setFields([
                { name: 'packageId', errors: [first.message] },
              ]);
              fieldError = true;
              return true;
            },
          );
        } catch (error) {
          if (values.packageId) void refetch();
          if (fieldError) return false;
          setNotice(
            isNotFound(error)
              ? '版本或套餐已变更，请重新选择'
              : '开通未确认，请核对租户列表和所选配置。',
          );
          return false;
        }
        message.success('租户已创建');
        onSuccess();
        return true;
      }}
    >
      <ProFormText
        name="name"
        label="租户名称"
        rules={[{ required: true, message: '请输入租户名称' }]}
      />
      <ProFormText
        name="adminEmailAddress"
        label="管理员邮箱"
        rules={[
          { required: true, message: '请输入管理员邮箱' },
          { type: 'email', message: '邮箱格式不正确' },
        ]}
      />
      <ProFormText.Password
        name="adminPassword"
        label="管理员密码"
        rules={[{ required: true, message: '请输入管理员密码' }]}
      />
      {editions && (
        <ProFormSelect
          name="editionId"
          label="功能版本（可选）"
          placeholder="不选则使用默认功能"
          options={editions.map((item) => ({
            value: item.id,
            label: item.displayName,
          }))}
          fieldProps={{ showSearch: { optionFilterProp: 'label' } }}
        />
      )}
      {canApplyPackage && (
        <ProFormSelect
          name="packageId"
          label="菜单套餐（可选）"
          placeholder="不选则下发全量菜单"
          options={options}
          fieldProps={{ showSearch: search, loading, onOpenChange }}
          extra={
            failed && (
              <Button type="link" onClick={() => refetch()}>
                套餐加载失败，重试
              </Button>
            )
          }
        />
      )}
      {notice && <Alert type="warning" showIcon title={notice} />}
    </ModalForm>
  );
};

export default CreateTenantModal;

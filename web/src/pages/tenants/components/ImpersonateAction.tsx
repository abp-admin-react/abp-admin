import { App, Button, Popconfirm } from 'antd';
import type React from 'react';
import { impersonateTenant } from '@/abp/account';
import { applyImpersonatedTokens } from '@/abp/oidc';
import type { TenantDto } from '@/abp/types';

type ImpersonateActionProps = {
  record: TenantDto;
};

const ImpersonateAction: React.FC<ImpersonateActionProps> = ({ record }) => {
  const { message } = App.useApp();

  return (
    <Popconfirm
      title={`确认以租户「${record.name}」的身份登录？`}
      description="您将以该租户管理员的身份进入系统，可随时通过顶部提示条返回。"
      onConfirm={async () => {
        try {
          const result = await impersonateTenant(record.id);
          await applyImpersonatedTokens(result);
          message.success('已切换到模拟身份');
          window.location.reload();
        } catch {}
      }}
    >
      <Button type="link" size="small">
        以此租户身份登录
      </Button>
    </Popconfirm>
  );
};

export default ImpersonateAction;

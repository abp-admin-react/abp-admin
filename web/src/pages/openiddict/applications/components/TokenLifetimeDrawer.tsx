import { DrawerForm, ProFormDigit } from '@ant-design/pro-components';
import { App } from 'antd';
import type React from 'react';
import {
  getOpenIddictApplicationTokenLifetime,
  updateOpenIddictApplicationTokenLifetime,
} from '@/abp/openIddictApplications';

const LIFETIME_FIELDS = [
  { name: 'accessTokenLifetime', label: 'Access token' },
  { name: 'authorizationCodeLifetime', label: 'Authorization code' },
  { name: 'deviceCodeLifetime', label: 'Device code' },
  { name: 'identityTokenLifetime', label: 'Identity token' },
  { name: 'refreshTokenLifetime', label: 'Refresh token' },
  { name: 'userCodeLifetime', label: 'User code' },
  { name: 'requestTokenLifetime', label: 'Request token（PAR）' },
  { name: 'issuedTokenLifetime', label: 'Issued token' },
];

type TokenLifetimeDrawerProps = {
  applicationId: string;
  clientId?: string | null;
  canUpdate: boolean;
  onClose: () => void;
};

const TokenLifetimeDrawer: React.FC<TokenLifetimeDrawerProps> = ({
  applicationId,
  clientId,
  canUpdate,
  onClose,
}) => {
  const { message } = App.useApp();

  return (
    <DrawerForm
      title={`Token 生命周期 - ${clientId ?? ''}`}
      open
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
      width={460}
      drawerProps={{ destroyOnHidden: true }}
      readonly={!canUpdate}
      submitter={canUpdate ? undefined : false}
      request={async () =>
        await getOpenIddictApplicationTokenLifetime(applicationId)
      }
      onFinish={async (values) => {
        if (!canUpdate) return false;
        await updateOpenIddictApplicationTokenLifetime(applicationId, values);
        message.success('已保存');
        return true;
      }}
    >
      {LIFETIME_FIELDS.map((field) => (
        <ProFormDigit
          key={field.name}
          name={field.name}
          label={`${field.label}（秒）`}
          min={1}
          placeholder="留空使用服务器默认"
          fieldProps={{ precision: 0, style: { width: '100%' } }}
        />
      ))}
    </DrawerForm>
  );
};

export default TokenLifetimeDrawer;

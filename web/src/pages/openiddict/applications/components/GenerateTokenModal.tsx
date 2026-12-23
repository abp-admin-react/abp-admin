import {
  ModalForm,
  ProFormSelect,
  ProFormText,
} from '@ant-design/pro-components';
import { Alert, Modal, Typography } from 'antd';
import type React from 'react';
import { useState } from 'react';
import { generateOpenIddictAccessToken } from '@/abp/openIddictApplications';

type GenerateTokenModalProps = {
  applicationId: string;
  clientId?: string | null;
  assignedScopes: string[];
  onClose: () => void;
};

const GenerateTokenModal: React.FC<GenerateTokenModalProps> = ({
  applicationId,
  clientId,
  assignedScopes,
  onClose,
}) => {
  const [tokenResult, setTokenResult] = useState<{
    accessToken: string;
    tokenType: string;
    expiresInSeconds: number;
    grantedScopes: string[];
  }>();

  if (!tokenResult)
    return (
      <ModalForm
        title={`生成 Access Token - ${clientId ?? ''}`}
        open
        onOpenChange={(open) => {
          if (!open) onClose();
        }}
        modalProps={{ destroyOnHidden: true }}
        onFinish={async (values) => {
          const result = await generateOpenIddictAccessToken(applicationId, {
            clientSecret: values.clientSecret,
            scopes: values.scopes,
          });
          setTokenResult(result);
          return false;
        }}
      >
        <ProFormText.Password
          name="clientSecret"
          label="Client Secret"
          placeholder="请输入该应用的 client secret（不会保存）"
          rules={[{ required: true, message: '请输入 client secret' }]}
          fieldProps={{ autoComplete: 'new-password' }}
        />
        <ProFormSelect
          name="scopes"
          label="Scopes"
          mode="multiple"
          placeholder="留空表示不请求 scope"
          options={assignedScopes.map((scope) => ({
            label: scope,
            value: scope,
          }))}
        />
      </ModalForm>
    );
  return (
    <Modal title="Access Token" open footer={null} onCancel={onClose}>
      <Alert
        type="warning"
        showIcon
        title="此 token 仅显示一次，请妥善保存"
        style={{ marginBottom: 16 }}
      />
      <Typography.Paragraph copyable={{ text: tokenResult.accessToken }}>
        <Typography.Text code ellipsis={{ tooltip: tokenResult.accessToken }}>
          {tokenResult.accessToken}
        </Typography.Text>
      </Typography.Paragraph>
      <Typography.Paragraph type="secondary">
        类型：{tokenResult.tokenType}；有效期：
        {tokenResult.expiresInSeconds} 秒
        {tokenResult.grantedScopes.length > 0 &&
          `；scopes：${tokenResult.grantedScopes.join(' ')}`}
      </Typography.Paragraph>
    </Modal>
  );
};

export default GenerateTokenModal;

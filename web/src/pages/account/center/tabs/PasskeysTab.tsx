import { type ProColumns, ProTable } from '@ant-design/pro-components';
import { App, Button, Space } from 'antd';
import type React from 'react';
import {
  deletePasskey,
  getPasskeyCreationOptions,
  queryPasskeys,
  registerPasskey,
  type UserPasskeyDto,
} from '@/abp/accountSecurity';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

function b64ToBuf(value: string) {
  const normalized = value.replace(/-/g, '+').replace(/_/g, '/');
  const pad =
    normalized.length % 4 === 0 ? '' : '='.repeat(4 - (normalized.length % 4));
  const binary = atob(normalized + pad);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i += 1) bytes[i] = binary.charCodeAt(i);
  return bytes.buffer;
}

function bufToB64(buffer: ArrayBuffer) {
  const bytes = new Uint8Array(buffer);
  let binary = '';
  bytes.forEach((b) => {
    binary += String.fromCharCode(b);
  });
  return btoa(binary)
    .replace(/\+/g, '-')
    .replace(/\//g, '_')
    .replace(/=+$/g, '');
}

const PasskeysTab: React.FC = () => {
  const { message } = App.useApp();

  const columns: ProColumns<UserPasskeyDto>[] = [
    { sorter: true, title: '名称', dataIndex: 'name', width: 180 },
    {
      sorter: true,
      title: '凭证',
      dataIndex: 'credentialId',
      ellipsis: true,
      width: 240,
    },
    {
      fixed: 'right' as const,
      title: '操作',
      render: (_, record) => (
        <Button
          type="link"
          danger
          size="small"
          onClick={async () => {
            await deletePasskey(record.credentialId);
            message.success('已删除');
            grid.refresh();
          }}
        >
          删除
        </Button>
      ),
    },
  ];
  const grid = useProQuery<UserPasskeyDto>(queryPasskeys, {
    name: '通行密钥',
    columns,
  });

  return (
    <Space orientation="vertical" style={{ width: '100%' }} size="middle">
      <Button
        type="primary"
        onClick={async () => {
          const options = await getPasskeyCreationOptions();
          const publicKey = JSON.parse(options.json);
          publicKey.challenge = b64ToBuf(publicKey.challenge);
          publicKey.user.id = b64ToBuf(publicKey.user.id);
          if (publicKey.excludeCredentials) {
            publicKey.excludeCredentials = publicKey.excludeCredentials.map(
              (c: { id: string }) => ({ ...c, id: b64ToBuf(c.id) }),
            );
          }
          const cred = (await navigator.credentials.create({
            publicKey,
          })) as PublicKeyCredential;
          const response = cred.response as AuthenticatorAttestationResponse;
          await registerPasskey({
            credentialJson: JSON.stringify(
              cred.toJSON?.() ?? {
                id: cred.id,
                rawId: bufToB64(cred.rawId),
                type: cred.type,
                clientExtensionResults: cred.getClientExtensionResults(),
                response: {
                  clientDataJSON: bufToB64(response.clientDataJSON),
                  attestationObject: bufToB64(response.attestationObject),
                },
              },
            ),
            name: 'browser',
          });
          message.success('Passkey 已注册');
          grid.refresh();
        }}
      >
        注册 Passkey
      </Button>

      <div className="admin-table-toolbar">{grid.searchBox}</div>
      <ProTable<UserPasskeyDto>
        {...listDefaults}
        aria-label="通行密钥"
        rowKey={(data) => data.credentialId}
        columns={columns}
        {...grid.queryProps}
      />
    </Space>
  );
};

export default PasskeysTab;

import {
  ModalForm,
  ProFormCheckbox,
  ProFormDependency,
  type ProFormInstance,
  ProFormSelect,
  ProFormText,
  ProFormTextArea,
} from '@ant-design/pro-components';
import { App, Tabs, Tag } from 'antd';
import type { CheckboxChangeEvent } from 'antd/es/checkbox';
import type React from 'react';
import { useRef } from 'react';
import {
  type CreateOpenIddictApplicationInput,
  createOpenIddictApplication,
  type OpenIddictApplicationDto,
  type OpenIddictScopeLookupDto,
  updateOpenIddictApplication,
} from '@/abp/openIddictApplications';
import {
  clientTypes,
  consentTypes,
  protocolOptions,
} from '../applicationTypes';

const APPLICATION_TYPES = [
  { label: '网站（web）', value: 'web' },
  { label: '原生应用（native）', value: 'native' },
];

const CLIENT_TYPES = protocolOptions(clientTypes);
const CONSENT_TYPES = protocolOptions(consentTypes);

const makeAbsoluteUriValidator = (multi: boolean) => {
  return (_: unknown, value?: string) => {
    const lines = multi
      ? (value || '')
          .split(/[\r\n,;]+/)
          .map((x) => x.trim())
          .filter(Boolean)
      : [(value || '').trim()].filter(Boolean);
    for (const line of lines) {
      try {
        new URL(line);
      } catch {
        return Promise.reject(new Error(`必须是绝对 URI：${line}`));
      }
    }
    return Promise.resolve();
  };
};

const absoluteUrisValidator = makeAbsoluteUriValidator(true);
const absoluteUriValidator = makeAbsoluteUriValidator(false);

type AppFormModalProps = {
  title: string;
  trigger: React.ReactElement;
  isEdit: boolean;
  record?: OpenIddictApplicationDto;
  scopeOptions: OpenIddictScopeLookupDto[];
  onSuccess: () => void;
};

const TAB_ITEMS_FORCE_RENDER = { forceRender: true } as const;

const AppFormModal: React.FC<AppFormModalProps> = ({
  title,
  trigger,
  isEdit,
  record,
  scopeOptions,
  onSuccess,
}) => {
  const { message, modal } = App.useApp();
  const formRef = useRef<ProFormInstance>(undefined);

  const availableScopes = new Map(
    scopeOptions.map((scope) => [scope.name, scope]),
  );
  for (const name of record?.scopes ?? []) {
    if (!availableScopes.has(name)) {
      availableScopes.set(name, { name, displayName: name, isBuiltIn: false });
    }
  }
  const scopeSelectOptions = [...availableScopes.values()].map((scope) => ({
    label: (
      <>
        {scope.name}
        {scope.isBuiltIn && (
          <Tag style={{ marginInlineStart: 4 }} color="blue">
            内置
          </Tag>
        )}
      </>
    ),
    value: scope.name,
  }));

  const onHybridChange = (event: CheckboxChangeEvent) => {
    if (event.target.checked) {
      formRef.current?.setFieldsValue({
        allowAuthorizationCodeFlow: true,
        allowImplicitFlow: true,
      });
    }
  };

  const onRequireParChange = (event: CheckboxChangeEvent) => {
    if (event.target.checked) {
      formRef.current?.setFieldsValue({
        enablePushedAuthorizationEndpoint: true,
      });
    }
  };

  return (
    <ModalForm
      title={title}
      trigger={trigger}
      width={720}
      formRef={formRef}
      modalProps={{
        destroyOnHidden: true,
        centered: true,
        styles: {
          body: {
            maxHeight: 'min(68dvh, 660px)',
            overflowY: 'auto',
            paddingInlineEnd: 8,
          },
        },
      }}
      submitter={{ searchConfig: { submitText: '保存' } }}
      preserve={false}
      initialValues={
        isEdit
          ? record
          : {
              clientType: 'public',
              applicationType: 'web',
              consentType: 'implicit',
            }
      }
      onFinish={async (values) => {
        const { clientSecret, ...input } =
          values as CreateOpenIddictApplicationInput;
        const data =
          input.clientType === 'confidential' && clientSecret?.trim()
            ? { ...input, clientSecret }
            : input;
        if (isEdit && record) {
          if (
            record.clientType === 'confidential' &&
            input.clientType === 'public'
          ) {
            const confirmed = await modal.confirm({
              title: `将「${record.clientId}」保存为公开客户端？`,
              content:
                '保存会移除已存的客户端密钥和公钥集，依赖这些凭据的服务将无法继续认证。',
              okText: '移除凭据并保存',
              cancelText: '返回编辑',
              okButtonProps: { danger: true },
              focusable: { autoFocusButton: 'cancel' },
            });
            if (!confirmed) return false;
          }
          await updateOpenIddictApplication(record.id, data);
          message.success('已更新');
        } else {
          await createOpenIddictApplication(data);
          message.success('已创建');
        }
        onSuccess();
        return true;
      }}
    >
      <Tabs
        items={[
          {
            ...TAB_ITEMS_FORCE_RENDER,
            key: 'general',
            label: '常规',
            children: (
              <>
                <ProFormText
                  name="clientId"
                  label="客户端 ID"
                  disabled={isEdit}
                  rules={[{ required: true }]}
                />
                <ProFormText
                  name="displayName"
                  label="显示名"
                  rules={[{ required: true }]}
                />
                <ProFormSelect
                  name="applicationType"
                  label="应用类型"
                  options={APPLICATION_TYPES}
                  rules={[{ required: true }]}
                />
                <ProFormSelect
                  name="clientType"
                  label="客户端类型"
                  options={CLIENT_TYPES}
                  rules={[{ required: true }]}
                />
                <ProFormSelect
                  name="consentType"
                  label="同意方式"
                  options={CONSENT_TYPES}
                  rules={[{ required: true }]}
                />
                <ProFormDependency name={['clientType']}>
                  {({ clientType }) =>
                    clientType === 'confidential' && (
                      <ProFormText.Password
                        name="clientSecret"
                        label="客户端密钥"
                        placeholder={
                          record?.clientType === 'confidential'
                            ? '留空保留已有凭据'
                            : '请输入客户端密钥'
                        }
                        rules={
                          record?.clientType === 'confidential'
                            ? []
                            : [
                                {
                                  required: true,
                                  whitespace: true,
                                  message: '请输入机密客户端的密钥',
                                },
                              ]
                        }
                        fieldProps={{ autoComplete: 'new-password' }}
                      />
                    )
                  }
                </ProFormDependency>
                <ProFormText name="clientUri" label="应用主页" />
                <ProFormText name="logoUri" label="应用图标地址" />
              </>
            ),
          },
          {
            ...TAB_ITEMS_FORCE_RENDER,
            key: 'uris',
            label: '回调地址',
            children: (
              <>
                <ProFormTextArea
                  name="redirectUris"
                  label="登录回调地址（每行一个）"
                  fieldProps={{ rows: 4 }}
                  rules={[{ validator: absoluteUrisValidator }]}
                />
                <ProFormTextArea
                  name="postLogoutRedirectUris"
                  label="退出后回调地址（每行一个）"
                  fieldProps={{ rows: 4 }}
                  rules={[{ validator: absoluteUrisValidator }]}
                />
                <ProFormText
                  name="frontChannelLogoutUri"
                  label="前端通道退出地址"
                  rules={[{ validator: absoluteUriValidator }]}
                />
              </>
            ),
          },
          {
            ...TAB_ITEMS_FORCE_RENDER,
            key: 'flows',
            label: '授权流程',
            children: (
              <>
                <ProFormDependency name={['allowHybridFlow']}>
                  {({ allowHybridFlow }) => (
                    <>
                      <ProFormCheckbox
                        name="allowAuthorizationCodeFlow"
                        disabled={!!allowHybridFlow}
                      >
                        Authorization Code
                      </ProFormCheckbox>
                      <ProFormCheckbox
                        name="allowImplicitFlow"
                        disabled={!!allowHybridFlow}
                      >
                        Implicit
                      </ProFormCheckbox>
                    </>
                  )}
                </ProFormDependency>
                <ProFormCheckbox
                  name="allowHybridFlow"
                  fieldProps={{ onChange: onHybridChange }}
                >
                  Hybrid（自动启用 Authorization Code 与 Implicit）
                </ProFormCheckbox>
                <ProFormCheckbox name="allowPasswordFlow">
                  Password
                </ProFormCheckbox>
                <ProFormCheckbox name="allowClientCredentialsFlow">
                  Client Credentials
                </ProFormCheckbox>
                <ProFormCheckbox name="allowRefreshTokenFlow">
                  Refresh Token
                </ProFormCheckbox>
                <ProFormCheckbox name="allowTokenExchangeFlow">
                  Token Exchange
                </ProFormCheckbox>
                <ProFormCheckbox name="allowDeviceAuthorizationFlow">
                  Device Authorization
                </ProFormCheckbox>
                <ProFormCheckbox name="enableEndSessionEndpoint">
                  启用 End Session 端点
                </ProFormCheckbox>
                <ProFormDependency name={['requirePushedAuthorization']}>
                  {({ requirePushedAuthorization }) => (
                    <ProFormCheckbox
                      name="enablePushedAuthorizationEndpoint"
                      disabled={!!requirePushedAuthorization}
                    >
                      启用 Pushed Authorization 端点
                    </ProFormCheckbox>
                  )}
                </ProFormDependency>
                <ProFormCheckbox name="requirePkce">要求 PKCE</ProFormCheckbox>
                <ProFormCheckbox
                  name="requirePushedAuthorization"
                  fieldProps={{ onChange: onRequireParChange }}
                >
                  强制 PAR（自动启用 Pushed Authorization 端点）
                </ProFormCheckbox>
              </>
            ),
          },
          {
            ...TAB_ITEMS_FORCE_RENDER,
            key: 'scopes',
            label: '授权范围',
            children: (
              <>
                <ProFormSelect
                  name="scopes"
                  label="允许的授权范围"
                  mode={scopeOptions.length ? 'multiple' : 'tags'}
                  extra={
                    scopeOptions.length
                      ? undefined
                      : '输入已知的授权范围名称，按回车添加。'
                  }
                  options={scopeSelectOptions}
                  fieldProps={{ showSearch: true, optionFilterProp: 'value' }}
                />
                <ProFormSelect
                  name="extensionGrantTypes"
                  label="Extension grant types"
                  mode="tags"
                  placeholder="输入后回车添加，例如 urn:ietf:params:oauth:grant-type:token-exchange 之外的自定义 grant"
                />
              </>
            ),
          },
        ]}
      />
    </ModalForm>
  );
};

export default AppFormModal;

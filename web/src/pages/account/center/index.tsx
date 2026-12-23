import {
  PageContainer,
  ProCard,
  ProForm,
  type ProFormInstance,
  ProFormText,
} from '@ant-design/pro-components';
import { useModel } from '@umijs/max';
import { Alert, App, Button, Collapse, Space, Spin } from 'antd';
import type React from 'react';
import { useEffect, useId, useRef, useState } from 'react';
import {
  changeMyPassword,
  getMyProfile,
  type ProfileDto,
  updateMyProfile,
} from '@/abp/account';
import { getLoginMethods } from '@/abp/accountSecurity';
import { getNickname } from '@/abp/userNickname';
import {
  NicknameAndEmailFields,
  showAccountFieldErrors,
} from '@/components/NicknameAndEmailFields';
import { pageBreadcrumb } from '@/components/PageHelp';
import { useAsyncData } from '@/hooks/useAsyncData';
import { confirmPasswordRules } from '../passwordRules';
import AvatarUpload from './AvatarUpload';
import AuthenticatorTab from './tabs/AuthenticatorTab';
import ContactConfirmSection from './tabs/ContactConfirmSection';
import DelegationTab from './tabs/DelegationTab';
import ExternalLoginsTab from './tabs/ExternalLoginsTab';
import LinkedAccountsTab from './tabs/LinkedAccountsTab';
import MembershipTab from './tabs/MembershipTab';
import PasskeysTab from './tabs/PasskeysTab';
import PersonalDataTab from './tabs/PersonalDataTab';
import SecuritySettingsTab from './tabs/SecuritySettingsTab';

type ProfileFormValues = ProfileDto & { nickname?: string };

const profileFields = [
  'userName',
  'email',
  'name',
  'surname',
  'phoneNumber',
] as const;

function profileFormFields(profile: ProfileDto) {
  return {
    nickname: getNickname(profile) ?? '',
    email: profile.email ?? '',
    name: profile.name ?? '',
    surname: profile.surname ?? '',
    phoneNumber: profile.phoneNumber ?? '',
  };
}

function AccountCenter() {
  const { initialState } = useModel('@@initialState');
  return <AccountCenterSession key={initialState?.sessionGeneration} />;
}

const AccountCenterSession: React.FC = () => {
  const { message, modal } = App.useApp();
  const { initialState, setInitialState } = useModel('@@initialState');
  const session = initialState?.currentUser?.employeeSession;
  const personalEmployee = session?.direct === true && !session.isBuiltIn;
  const profileFormKey = useId();
  const [active, setActive] = useState('profile');
  const contacts = useRef<HTMLElement>(null);
  function confirmContacts() {
    setActive('profile');
    requestAnimationFrame(() => {
      contacts.current?.focus({ preventScroll: true });
      contacts.current?.scrollIntoView?.({ block: 'center' });
    });
  }
  const profileFormRef = useRef<ProFormInstance<ProfileFormValues>>(undefined);
  const profileLifetime = useRef<AbortController | undefined>(undefined);
  const [profile, setProfile] = useState<ProfileDto>();
  const [contactRefreshKey, setContactRefreshKey] = useState(0);
  const settings = initialState?.settingValues ?? {};
  const canUpdateEmail =
    settings['Abp.Identity.User.IsEmailUpdateEnabled'] !== 'false';

  useEffect(() => {
    const lifetime = new AbortController();
    profileLifetime.current = lifetime;
    return () => lifetime.abort();
  }, []);

  function reloadAfterConflict(signal: AbortSignal) {
    modal.confirm({
      title: '个人资料已更新',
      content: '载入最新资料会替换表单中未保存的输入。',
      okText: '载入最新资料',
      cancelText: '保留当前输入',
      focusable: { autoFocusButton: 'cancel' },
      onOk: async () => {
        if (signal.aborted) return;
        const latest = await getMyProfile(signal);
        if (signal.aborted) return;
        profileFormRef.current?.setFieldsValue(profileFormFields(latest));
        setProfile(latest);
        setContactRefreshKey((key) => key + 1);
      },
    });
  }

  return (
    <PageContainer
      title="个人中心"
      breadcrumb={pageBreadcrumb(
        '个人账户',
        '个人中心',
        '修改个人资料、密码和登录验证方式。',
      )}
    >
      <ProCard
        tabs={{
          activeKey: active,
          tabBarGutter: 16,
          onChange: setActive,
          items: [
            {
              key: 'profile',
              label: '个人资料',
              children: (
                <Space
                  orientation="vertical"
                  size="large"
                  style={{ width: '100%' }}
                >
                  <AvatarUpload />
                  <ProForm<ProfileFormValues>
                    scrollToFirstError={{ focus: true }}
                    formKey={profileFormKey}
                    formRef={profileFormRef}
                    request={async () => {
                      const current = await getMyProfile();
                      setProfile(current);
                      return { ...current, nickname: getNickname(current) };
                    }}
                    submitter={{ searchConfig: { submitText: '保存资料' } }}
                    onReset={() => {
                      if (profile) {
                        profileFormRef.current?.setFieldsValue(
                          profileFormFields(profile),
                        );
                      }
                    }}
                    onFinish={async (values) => {
                      const signal = profileLifetime.current?.signal;
                      if (!profile?.userName || !signal || signal.aborted)
                        return false;
                      const nickname = values.nickname?.trim();
                      let saved: ProfileDto;
                      try {
                        const current = await getMyProfile(signal);
                        if (signal.aborted) return false;
                        if (
                          profileFields.some(
                            (key) =>
                              (current[key] ?? '') !== (profile[key] ?? ''),
                          ) ||
                          getNickname(current) !== getNickname(profile)
                        ) {
                          reloadAfterConflict(signal);
                          return false;
                        }
                        saved = await updateMyProfile(
                          {
                            userName: profile.userName,
                            email: values.email,
                            name: values.name,
                            surname: values.surname,
                            phoneNumber: values.phoneNumber,
                            concurrencyStamp: current.concurrencyStamp,
                            ...(nickname && nickname !== getNickname(profile)
                              ? { extraProperties: { Nickname: nickname } }
                              : {}),
                          },
                          (errors) =>
                            !signal.aborted &&
                            showAccountFieldErrors(
                              profileFormRef.current,
                              errors,
                            ),
                          signal,
                        );
                      } catch (error) {
                        if (
                          !signal.aborted &&
                          (error as { response?: { status?: number } } | null)
                            ?.response?.status === 409
                        ) {
                          reloadAfterConflict(signal);
                        }
                        return false;
                      }
                      if (signal.aborted) return false;
                      setProfile(saved);
                      message.success('资料已保存');
                      setContactRefreshKey((k) => k + 1);
                      setInitialState((state) =>
                        state?.currentUser &&
                        state.currentUser.userid ===
                          initialState?.currentUser?.userid &&
                        state.sessionGeneration ===
                          initialState?.sessionGeneration
                          ? {
                              ...state,
                              currentUser: {
                                ...state.currentUser,
                                name:
                                  getNickname(saved) ||
                                  saved.name ||
                                  saved.email ||
                                  saved.userName,
                                userName: saved.userName,
                                email: saved.email,
                              },
                            }
                          : state,
                      );
                      return true;
                    }}
                  >
                    <NicknameAndEmailFields
                      nicknameRequired={!!(profile && getNickname(profile))}
                      emailDisabled={!canUpdateEmail}
                    />
                    <ProFormText name="name" label="名" />
                    <ProFormText name="surname" label="姓" />
                    <ProFormText name="phoneNumber" label="手机号" />
                  </ProForm>
                  <section
                    aria-label="确认联系方式"
                    tabIndex={-1}
                    ref={contacts}
                  >
                    <ContactConfirmSection refreshKey={contactRefreshKey} />
                  </section>
                </Space>
              ),
            },
            {
              key: 'security',
              label: '登录与安全',
              children: active === 'security' && (
                <LoginMethods
                  profile={profile}
                  confirmContacts={confirmContacts}
                />
              ),
            },
            ...(session?.direct
              ? [
                  {
                    key: 'connections',
                    label: '账号关联',
                    children: active === 'connections' && (
                      <Collapse
                        accordion
                        destroyOnHidden
                        items={[
                          {
                            key: 'membership',
                            label: '关联本人会员',
                            children: <MembershipTab />,
                          },
                          ...(personalEmployee
                            ? [
                                {
                                  key: 'staff',
                                  label: '切换员工账号',
                                  children: (
                                    <>
                                      <p>
                                        切换后以目标员工的身份和权限工作，会员身份保持独立。
                                      </p>
                                      <LinkedAccountsTab />
                                    </>
                                  ),
                                },
                              ]
                            : []),
                        ]}
                      />
                    ),
                  },
                ]
              : []),
            {
              key: 'delegation',
              label: '权限委托',
              children: <DelegationTab />,
            },
            {
              key: 'personal-data',
              label: '个人数据',
              children: <PersonalDataTab canDelete={personalEmployee} />,
            },
          ],
        }}
      />
    </PageContainer>
  );
};

function LoginMethods({
  profile,
  confirmContacts,
}: {
  profile?: ProfileDto;
  confirmContacts: () => void;
}) {
  const { message } = App.useApp();
  const { data, loading, refresh } = useAsyncData(getLoginMethods);
  const [open, setOpen] = useState<string>();
  if (!data)
    return loading ? (
      <Spin aria-label="读取登录方式" />
    ) : (
      <Alert
        type="error"
        title="无法读取登录方式"
        action={
          <Button onClick={() => refresh().catch(() => undefined)}>重试</Button>
        }
      />
    );
  const items = [
    ...(profile &&
    !profile.isExternal &&
    profile.hasPassword !== false &&
    data.hasPassword
      ? [
          {
            key: 'password',
            label: '修改密码',
            extra: '已设置',
            children: (
              <ProForm
                submitter={{ searchConfig: { submitText: '修改密码' } }}
                onFinish={async (values) => {
                  await changeMyPassword({
                    currentPassword: values.currentPassword,
                    newPassword: values.newPassword,
                  });
                  message.success('密码已修改');
                  setOpen(undefined);
                  return true;
                }}
              >
                <ProFormText.Password
                  name="currentPassword"
                  label="当前密码"
                  rules={[{ required: true, message: '请输入当前密码' }]}
                />
                <ProFormText.Password
                  name="newPassword"
                  label="新密码"
                  rules={[{ required: true, message: '请输入新密码' }]}
                />
                <ProFormText.Password
                  name="confirmPassword"
                  label="确认新密码"
                  dependencies={['newPassword']}
                  rules={confirmPasswordRules}
                />
              </ProForm>
            ),
          },
        ]
      : []),
    {
      key: 'factor',
      label: '双因素认证',
      extra: data.twoFactorEnabled ? '已启用' : '未启用',
      children: <SecuritySettingsTab />,
    },
    {
      key: 'passkey',
      label: '通行密钥',
      extra: data.passkeyCount ? `已添加 ${data.passkeyCount} 个` : '未添加',
      children: <PasskeysTab />,
    },
    {
      key: 'authenticator',
      label: '验证器应用',
      extra: data.authenticatorEnabled ? '已启用' : '未启用',
      children: <AuthenticatorTab />,
    },
    {
      key: 'external',
      label: '第三方登录',
      extra: data.externalLoginCount
        ? `已关联 ${data.externalLoginCount} 个`
        : '未关联',
      children: <ExternalLoginsTab />,
    },
  ];

  return (
    <Space orientation="vertical" size="middle" style={{ width: '100%' }}>
      {!data.hasConfirmedContact && (
        <Alert
          type="warning"
          showIcon
          title="启用双因素认证前，请先确认邮箱或手机号。"
          action={
            <Button size="small" onClick={confirmContacts}>
              确认联系方式
            </Button>
          }
        />
      )}
      <Collapse
        accordion
        activeKey={open ? [open] : []}
        destroyOnHidden
        onChange={(keys) => {
          if (open) void refresh().catch(() => undefined);
          setOpen(keys[0]);
        }}
        items={items.map((item) =>
          item.key === open ? { ...item, extra: undefined } : item,
        )}
      />
    </Space>
  );
}

export default AccountCenter;

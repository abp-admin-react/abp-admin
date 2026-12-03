import {
  PageContainer,
  ProCard,
  ProForm,
  type ProFormInstance,
  ProFormText,
} from '@ant-design/pro-components';
import { useModel } from '@umijs/max';
import { App, Space } from 'antd';
import React, { useEffect, useId, useRef, useState } from 'react';
import {
  changeMyPassword,
  getMyProfile,
  type ProfileDto,
  updateMyProfile,
} from '@/abp/account';
import { getNickname } from '@/abp/userNickname';
import {
  NicknameAndEmailFields,
  showAccountFieldErrors,
} from '@/components/NicknameAndEmailFields';
import AvatarUpload from './AvatarUpload';
import AuthenticatorTab from './tabs/AuthenticatorTab';
import ContactConfirmSection from './tabs/ContactConfirmSection';
import DelegationTab from './tabs/DelegationTab';
import ExternalLoginsTab from './tabs/ExternalLoginsTab';
import LinkedAccountsTab from './tabs/LinkedAccountsTab';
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
  const profileFormKey = useId();
  const profileFormRef = useRef<ProFormInstance<ProfileFormValues>>(undefined);
  const profileLifetime = useRef<AbortController | undefined>(undefined);
  const [profile, setProfile] = useState<ProfileDto>();
  // 资料保存成功后递增，通知联系方式确认面板重拉确认状态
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
    <PageContainer>
      <ProCard
        tabs={{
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
                        // 联系方式确认和安全设置也会更新并发戳。只有资料仍与表单快照相同时才使用新戳。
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
                  <ContactConfirmSection refreshKey={contactRefreshKey} />
                </Space>
              ),
            },
            profile?.isExternal || profile?.hasPassword === false
              ? null
              : {
                  key: 'password',
                  label: '修改密码',
                  children: (
                    <ProForm
                      submitter={{ searchConfig: { submitText: '修改密码' } }}
                      onFinish={async (values) => {
                        await changeMyPassword({
                          currentPassword: values.currentPassword,
                          newPassword: values.newPassword,
                        });
                        message.success('密码已修改');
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
                        rules={[
                          { required: true, message: '请再次输入新密码' },
                          ({ getFieldValue }) => ({
                            validator(_, value) {
                              if (
                                !value ||
                                getFieldValue('newPassword') === value
                              ) {
                                return Promise.resolve();
                              }
                              return Promise.reject(
                                new Error('两次输入的密码不一致'),
                              );
                            },
                          }),
                        ]}
                      />
                    </ProForm>
                  ),
                },
            {
              key: 'security',
              label: '安全设置',
              children: <SecuritySettingsTab />,
            },
            {
              key: 'logins',
              label: '账号关联',
              children: <ExternalLoginsTab />,
            },
            {
              key: 'linked-accounts',
              label: '多账号',
              children: <LinkedAccountsTab />,
            },
            {
              key: 'authenticator',
              label: 'Authenticator',
              children: <AuthenticatorTab />,
            },
            {
              key: 'passkeys',
              label: 'Passkey',
              children: <PasskeysTab />,
            },
            {
              key: 'delegation',
              label: '权限委托',
              children: <DelegationTab />,
            },
            {
              key: 'personal-data',
              label: '个人数据',
              children: <PersonalDataTab />,
            },
          ].filter(Boolean) as any,
        }}
      />
    </PageContainer>
  );
};

export default AccountCenter;

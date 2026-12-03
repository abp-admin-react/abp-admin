import { PageContainer } from '@ant-design/pro-components';
import { history, useModel } from '@umijs/max';
import { Button, Card, Form, Input, message } from 'antd';
import React, { useEffect, useRef, useState } from 'react';
import { changeMyPassword } from '@/abp/account';
import { getCurrentAccountStatus } from '@/abp/identity';

/**
 * 强制改密页面。
 * 当用户被要求下次登录改密或密码已过期时，登录后自动重定向到此页面。
 * 改密成功后跳转回首页。
 */
const ForceChangePasswordPage: React.FC = () => {
  const [form] = Form.useForm();
  const { initialState, setInitialState } = useModel('@@initialState');
  const [reason, setReason] = useState<string>();
  const [loading, setLoading] = useState(false);
  const pageLifetime = useRef<AbortController | null>(null);

  useEffect(() => {
    const controller = new AbortController();
    pageLifetime.current = controller;
    form.resetFields();
    setReason(undefined);
    setLoading(false);
    getCurrentAccountStatus()
      .then((status) => {
        if (controller.signal.aborted) return;
        if (!status.shouldChangePassword) {
          // 不需要改密，直接跳回首页
          history.replace('/');
          return;
        }
        setReason(status.reason);
      })
      .catch(() => {
        // 接口异常时也允许改密
      });
    return () => controller.abort();
  }, [form, initialState?.sessionGeneration]);

  const handleSubmit = async (values: {
    currentPassword: string;
    newPassword: string;
    confirmPassword: string;
  }) => {
    if (values.newPassword !== values.confirmPassword) {
      message.error('两次输入的新密码不一致');
      return;
    }

    const signal = pageLifetime.current?.signal;
    if (!signal || signal.aborted) return;
    setLoading(true);
    try {
      await changeMyPassword(
        {
          currentPassword: values.currentPassword,
          newPassword: values.newPassword,
        },
        signal,
      );
      if (signal.aborted) return;
      if (initialState?.fetchUserInfo) {
        const currentUser = await initialState.fetchUserInfo();
        if (signal.aborted) return;
        if (currentUser?.userid === initialState.currentUser?.userid) {
          setInitialState((s) =>
            s?.sessionGeneration === initialState.sessionGeneration &&
            s?.currentUser?.userid === currentUser?.userid
              ? { ...s, currentUser }
              : s,
          );
        }
      }
      message.success('密码修改成功');
      history.replace('/');
    } catch (error: any) {
      if (signal.aborted) return;
      const errorMessage =
        error?.response?.data?.error?.message || '密码修改失败';
      message.error(errorMessage);
    } finally {
      if (!signal.aborted) setLoading(false);
    }
  };

  return (
    <PageContainer>
      <Card style={{ maxWidth: 480, margin: '0 auto' }}>
        {reason && (
          <p style={{ marginBottom: 24, color: '#faad14' }}>{reason}</p>
        )}
        <Form form={form} layout="vertical" onFinish={handleSubmit}>
          <Form.Item
            name="currentPassword"
            label="当前密码"
            rules={[{ required: true, message: '请输入当前密码' }]}
          >
            <Input.Password
              autoComplete="current-password"
              placeholder="请输入当前密码"
            />
          </Form.Item>
          <Form.Item
            name="newPassword"
            label="新密码"
            rules={[
              { required: true, message: '请输入新密码' },
              { min: 6, message: '密码长度至少 6 位' },
            ]}
          >
            <Input.Password
              autoComplete="new-password"
              placeholder="请输入新密码"
            />
          </Form.Item>
          <Form.Item
            name="confirmPassword"
            label="确认新密码"
            rules={[
              { required: true, message: '请再次输入新密码' },
              ({ getFieldValue }) => ({
                validator(_, value) {
                  if (!value || getFieldValue('newPassword') === value) {
                    return Promise.resolve();
                  }
                  return Promise.reject(new Error('两次输入的密码不一致'));
                },
              }),
            ]}
          >
            <Input.Password
              autoComplete="new-password"
              placeholder="请再次输入新密码"
            />
          </Form.Item>
          <Form.Item>
            <Button type="primary" htmlType="submit" loading={loading} block>
              确认修改
            </Button>
          </Form.Item>
        </Form>
      </Card>
    </PageContainer>
  );
};

export default ForceChangePasswordPage;

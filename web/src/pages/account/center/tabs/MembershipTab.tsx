import { App, Button, Form, Input, Result, Spin, Typography } from 'antd';
import { useEffect, useState } from 'react';
import {
  connectMember,
  getMyMembership,
  type MyMembershipDto,
} from '@/abp/members';
import { isNotFound } from '@/requestErrorConfig';

export default function MembershipTab() {
  const { message } = App.useApp();
  const [state, setState] = useState<MyMembershipDto>();
  const [failed, setFailed] = useState(false);
  const [loading, setLoading] = useState(false);
  const [reload, setReload] = useState(0);
  const [form] = Form.useForm<{ code: string }>();

  useEffect(() => {
    let active = true;
    setFailed(false);
    getMyMembership()
      .then((result) => {
        if (active) setState(result);
      })
      .catch(() => {
        if (active) setFailed(true);
      });
    return () => {
      active = false;
    };
  }, [reload]);

  if (failed)
    return (
      <Result
        status="warning"
        title="无法读取本人关联"
        subTitle="请用自己的员工账号直接登录后重试。"
        extra={
          <Button onClick={() => setReload((v) => v + 1)}>重新加载</Button>
        }
      />
    );
  if (!state) return <Spin />;
  if (state.memberId)
    return (
      <>
        <Typography.Title level={4}>已关联本人会员账号</Typography.Title>
        <Typography.Paragraph copyable={{ text: state.memberId }}>
          会员 ID {state.memberId}
        </Typography.Paragraph>
        <Typography.Paragraph>
          两端仍需分别登录。需要解除关联时，请联系其他有权的会员管理员。
        </Typography.Paragraph>
      </>
    );
  return (
    <Form
      form={form}
      layout="vertical"
      style={{ maxWidth: 480 }}
      onFinish={async ({ code }) => {
        setLoading(true);
        try {
          await connectMember({ code: code.trim().toUpperCase() });
          form.resetFields();
          message.success('已关联本人会员');
          setState(undefined);
          setReload((v) => v + 1);
        } catch (error) {
          form.setFields([
            {
              name: 'code',
              errors: [
                isNotFound(error)
                  ? '未找到会员，请重新生成关联码。'
                  : '关联未完成，请确认使用的是本人的有效关联码。',
              ],
            },
          ]);
        } finally {
          setLoading(false);
        }
      }}
    >
      <Typography.Title level={4}>关联本人会员账号</Typography.Title>
      <Typography.Paragraph>
        先登录同一租户的会员中心，展开「关联本人员工账号」，验证会员密码后生成关联码。
      </Typography.Paragraph>
      <Typography.Paragraph type="secondary">
        关联只记录两个账号属于同一人。密码、登录会话和权限各自独立。每个账号只能关联一次，请勿使用他人发来的码。
      </Typography.Paragraph>
      <Form.Item
        label="一次性关联码"
        name="code"
        rules={[
          { required: true, message: '请输入关联码' },
          { pattern: /^[0-9a-fA-F]{32}$/, message: '请输入完整的 32 位关联码' },
        ]}
        normalize={(value: string) => value.trim()}
        extra="5 分钟内有效，退出会员端或重新生成后失效。"
      >
        <Input autoComplete="one-time-code" spellCheck={false} allowClear />
      </Form.Item>
      <Button type="primary" htmlType="submit" loading={loading}>
        确认关联本人会员
      </Button>
    </Form>
  );
}

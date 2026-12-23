import { Form, type FormInstance, Input } from 'antd';
import type { AbpValidationError } from '@/requestErrorConfig';

export function NicknameAndEmailFields({
  nicknameRequired,
  emailDisabled = false,
  emailMasked = false,
}: {
  nicknameRequired: boolean;
  emailDisabled?: boolean;
  emailMasked?: boolean;
}) {
  return (
    <>
      <Form.Item
        name="nickname"
        label="昵称"
        extra="昵称可以重名，请勿使用邮箱地址。"
        rules={[
          {
            required: nicknameRequired,
            whitespace: true,
            message: '请输入昵称',
          },
        ]}
      >
        <Input autoComplete="nickname" maxLength={64} allowClear />
      </Form.Item>
      <Form.Item
        name="email"
        label="邮箱"
        extra={
          emailMasked
            ? '联系方式已脱敏，保存时保留原值。'
            : '用于登录当前租户。'
        }
        validateTrigger="onBlur"
        rules={
          emailMasked
            ? []
            : [
                { required: true, message: '请输入邮箱' },
                { type: 'email', message: '邮箱格式不正确' },
              ]
        }
      >
        <Input
          disabled={emailDisabled || emailMasked}
          autoComplete="email"
          inputMode="email"
          allowClear
        />
      </Form.Item>
    </>
  );
}

export function showAccountFieldErrors(
  form: FormInstance | undefined,
  errors: AbpValidationError[],
) {
  if (!form || !errors.length) return false;
  const messages: Record<'nickname' | 'email', string[]> = {
    nickname: [],
    email: [],
  };
  for (const error of errors) {
    if (
      !error?.message ||
      !Array.isArray(error.members) ||
      !error.members.length
    )
      return false;
    for (const member of error.members) {
      if (member !== 'nickname' && member !== 'email') return false;
      messages[member].push(error.message);
    }
  }
  const fields = (['nickname', 'email'] as const)
    .filter((name) => messages[name].length > 0)
    .map((name) => ({ name, errors: messages[name] }));
  form.setFields(fields);
  requestAnimationFrame(() => form.focusField(fields[0].name));
  return true;
}

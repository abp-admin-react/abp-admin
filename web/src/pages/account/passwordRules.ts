import type { FormItemProps } from 'antd';

export const confirmPasswordRules: FormItemProps['rules'] = [
  { required: true, message: '请再次输入新密码' },
  ({ getFieldValue }) => ({
    validator(_, value) {
      if (!value || getFieldValue('newPassword') === value) {
        return Promise.resolve();
      }
      return Promise.reject(new Error('两次输入的密码不一致'));
    },
  }),
];

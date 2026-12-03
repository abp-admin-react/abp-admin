import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider, notification } from 'antd';
import zhCN from 'antd/locale/zh_CN';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { errorConfig } from '@/requestErrorConfig';
import { UserForm } from './UserForms';

const { request } = vi.hoisted(() => ({ request: vi.fn() }));
vi.mock('@umijs/max', () => ({ request }));

const messages = { nickname: '昵称不能是邮箱地址。', email: '邮箱已被占用。' };
type Field = keyof typeof messages;

function rejectRequest(
  status: number,
  body: {
    code: string;
    message?: string;
    validationErrors?: { message: string; members: string[] }[];
  },
) {
  request.mockImplementationOnce(async (_url, options) => {
    const error = Object.assign(new Error('Request failed'), {
      response: { status, data: { error: body } },
    });
    // Umi 先执行应用的错误处理器，再将同一请求拒绝给调用者。
    errorConfig.errorConfig?.errorHandler?.(error, options);
    throw error;
  });
}

async function openCreateForm() {
  const onSuccess = vi.fn();
  render(
    <ConfigProvider locale={zhCN}>
      <App>
        <UserForm
          title="新建用户"
          onClose={vi.fn()}
          roles={[]}
          onSuccess={onSuccess}
        />
      </App>
    </ConfigProvider>,
  );
  const dialog = await screen.findByRole('dialog', { name: '新建用户' });
  const nickname = await within(dialog).findByLabelText('昵称');
  const email = within(dialog).getByLabelText('邮箱');
  const password = within(dialog).getByLabelText('密码');
  const submit = within(dialog).getByRole('button', {
    name: /确\s*定|提\s*交|OK|Submit/i,
  });
  fireEvent.change(nickname, { target: { value: 'newuser@example.org' } });
  fireEvent.change(email, { target: { value: 'newuser@example.org' } });
  fireEvent.change(password, { target: { value: 'Test-pass-123!' } });
  fireEvent.click(submit);
  return { dialog, nickname, email, password, submit, onSuccess };
}

describe('新建用户字段错误', () => {
  beforeEach(() => {
    request.mockReset();
    vi.spyOn(notification, 'error').mockImplementation(() => {});
  });
  afterEach(() => vi.restoreAllMocks());

  it.each<{ title: string; conflicts: Field[] }>([
    { title: '昵称格式错误', conflicts: ['nickname'] },
    { title: '只重复邮箱', conflicts: ['email'] },
    { title: '邮箱形昵称且邮箱已被占用', conflicts: ['email', 'nickname'] },
  ])('$title 时逐项标错，原弹窗内改正后可重新提交', async ({ conflicts }) => {
    rejectRequest(400, {
      code: 'Client:ValidationFailed',
      validationErrors: conflicts.map((field) => ({
        members: [field],
        message: messages[field],
      })),
    });
    const form = await openCreateForm();
    for (const field of ['nickname', 'email'] as const) {
      if (conflicts.includes(field)) {
        await within(form.dialog).findByText(messages[field]);
        expect(form[field]).toHaveAttribute('aria-invalid', 'true');
        expect(form[field]).toHaveAccessibleDescription(
          expect.stringContaining(messages[field]),
        );
      } else {
        expect(form[field]).not.toHaveAttribute('aria-invalid', 'true');
        expect(within(form.dialog).queryByText(messages[field])).toBeNull();
      }
    }
    await waitFor(() =>
      expect(
        form[conflicts.includes('nickname') ? 'nickname' : 'email'],
      ).toHaveFocus(),
    );
    expect(form.nickname).toHaveValue('newuser@example.org');
    expect(form.email).toHaveValue('newuser@example.org');
    expect(form.password).toHaveValue('Test-pass-123!');
    expect(form.onSuccess).not.toHaveBeenCalled();
    expect(notification.error).not.toHaveBeenCalled();

    const values = {
      nickname: 'newuser@example.org',
      email: 'newuser@example.org',
      password: 'Test-pass-123!',
    };
    for (const field of conflicts) {
      values[field] =
        field === 'nickname' ? 'corrected' : 'corrected@example.org';
      fireEvent.change(form[field], { target: { value: values[field] } });
    }
    request.mockResolvedValueOnce({ id: 'created-id' });
    fireEvent.click(form.submit);
    await waitFor(() => expect(form.onSuccess).toHaveBeenCalledOnce());
    expect(request).toHaveBeenLastCalledWith(
      '/api/identity/users/by-nickname',
      expect.objectContaining({
        method: 'POST',
        data: expect.objectContaining(values),
      }),
    );
  });

  it.each([
    {
      status: 500,
      body: { code: 'Client:Unexpected', message: '服务暂不可用' },
      text: '服务暂不可用',
    },
    {
      status: 400,
      body: {
        code: 'Client:ValidationFailed',
        validationErrors: [
          { members: ['email'], message: messages.email },
          { members: [], message: '其他校验失败' },
        ],
      },
      text: `${messages.email}; 其他校验失败`,
    },
  ])(
    'HTTP $status 无法完整定位字段时显示一次全局通知',
    async ({ status, body, text }) => {
      rejectRequest(status, body);
      const form = await openCreateForm();
      await waitFor(() => expect(notification.error).toHaveBeenCalledOnce());
      expect(notification.error).toHaveBeenCalledWith({
        title: `HTTP ${status}`,
        description: text,
      });
      expect(form.email).not.toHaveAttribute('aria-invalid', 'true');
      expect(form.onSuccess).not.toHaveBeenCalled();
    },
  );
});

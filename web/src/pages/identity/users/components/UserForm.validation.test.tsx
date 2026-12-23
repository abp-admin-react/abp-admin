import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import zhCN from 'antd/locale/zh_CN';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { innerProvider } from '@/app';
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
    errorConfig.errorConfig?.errorHandler?.(error, options);
    throw error;
  });
}

async function openCreateForm() {
  const onSuccess = vi.fn();
  render(
    <ConfigProvider locale={zhCN}>
      <App>
        {innerProvider(
          <UserForm
            title="新建用户"
            onClose={vi.fn()}
            roles={[]}
            onSuccess={onSuccess}
          />,
        )}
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
  });

  it('编辑时掩码只读且不会触发邮箱格式校验，无安全信息权时不显示锁定设置', async () => {
    const onSuccess = vi.fn();
    request.mockResolvedValueOnce({});
    render(
      <ConfigProvider locale={zhCN}>
        <App>
          {innerProvider(
            <UserForm
              title="编辑员工"
              onClose={vi.fn()}
              roles={[]}
              record={{
                id: 'masked',
                userName: '',
                email: '***',
                phoneNumber: '138****0001',
                lockoutEnabled: true,
                isActive: true,
              }}
              onSuccess={onSuccess}
            />,
          )}
        </App>
      </ConfigProvider>,
    );
    const dialog = within(
      await screen.findByRole('dialog', { name: '编辑员工' }),
    );
    expect(await dialog.findByDisplayValue('***')).toBeDisabled();
    fireEvent.click(dialog.getByText('更多选项'));
    expect(await dialog.findByDisplayValue('138****0001')).toBeDisabled();
    expect(dialog.queryByText('允许登录失败锁定')).toBeNull();
    fireEvent.change(dialog.getByLabelText('昵称'), {
      target: { value: '小周' },
    });
    fireEvent.click(
      dialog.getByRole('button', { name: /确\s*定|提\s*交|OK|Submit/i }),
    );
    await waitFor(() => expect(onSuccess).toHaveBeenCalledOnce());
    expect(request).toHaveBeenCalledWith(
      '/api/identity/users/masked',
      expect.objectContaining({
        method: 'PUT',
        data: expect.objectContaining({
          userName: 'masked',
          email: '***',
          extraProperties: { Nickname: '小周' },
        }),
      }),
    );
  });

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
    expect(document.querySelector('.ant-notification-notice')).toBeNull();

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
      const title = await screen.findByText(`HTTP ${status}`);
      expect(title.closest('.ant-notification-notice')).toHaveTextContent(text);
      expect(
        document.querySelectorAll('.ant-notification-notice'),
      ).toHaveLength(1);
      expect(form.email).not.toHaveAttribute('aria-invalid', 'true');
      expect(form.onSuccess).not.toHaveBeenCalled();
    },
  );
});

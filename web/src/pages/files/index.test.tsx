import {
  act,
  fireEvent,
  render,
  renderHook,
  screen,
  waitFor,
} from '@testing-library/react';
import { App } from 'antd';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as imaging from '@/abp/imaging';
import * as fileManagement from '@/services/fileManagement';

let mockAccess: Record<string, boolean> = {};

vi.mock('@umijs/max', () => ({
  useAccess: () => mockAccess,
  useIntl: () => ({
    formatMessage: ({ id }: { id: string }) => id,
  }),
}));

vi.mock('@/abp/imaging', async () => {
  const actual =
    await vi.importActual<typeof import('@/abp/imaging')>('@/abp/imaging');
  return {
    ...actual,
    queryFiles: vi.fn(),
  };
});

vi.mock('@/services/fileManagement', async () => {
  const actual = await vi.importActual<
    typeof import('@/services/fileManagement')
  >('@/services/fileManagement');
  return {
    ...actual,
    getFileList: vi.fn(),
    getFileConfiguration: vi.fn(),
    uploadFile: vi.fn(),
    createDirectory: vi.fn(),
    getDownloadInfo: vi.fn(),
    renameFile: vi.fn(),
    moveFile: vi.fn(),
    deleteFile: vi.fn(),
  };
});

import FileThumbnailCell from './FileThumbnailCell';
import FilesPage from './index';
import { useFileActions } from './useFileActions';

const allPermissions = {
  canCreateFile: true,
  canUpdateFile: true,
  canDeleteFile: true,
  canMoveFile: true,
  canGetFileDownloadInfo: true,
};

it('文件查看角色预览缩略图无需请求下载凭证', async () => {
  const { result } = renderHook(() => useFileActions(false), { wrapper: App });
  await act(() =>
    result.current.handlePreview({
      id: 'file-id',
      thumbnailUrl: '/thumbnail',
    }),
  );
  expect(result.current.previewSrc).toBe('/thumbnail');
  expect(fileManagement.getDownloadInfo).not.toHaveBeenCalled();
});

function selectFile(container: HTMLElement) {
  const input = container.querySelector('input[type="file"]');
  if (!input) throw new Error('未找到上传控件');
  fireEvent.change(input, {
    target: {
      files: [new File(['hello'], 'hello.txt', { type: 'text/plain' })],
    },
  });
}

describe('FilesPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockAccess = { ...allPermissions };

    vi.mocked(fileManagement.getFileConfiguration).mockResolvedValue({
      maxByteSizeForEachFile: 50 * 1024 * 1024,
      maxByteSizeForEachUpload: 50 * 1024 * 1024,
      maxFileQuantityForEachUpload: 1,
      allowOnlyConfiguredFileExtensions: false,
      fileExtensionsConfiguration: {},
    } as API.PublicFileContainerConfiguration);

    vi.mocked(fileManagement.getFileList).mockResolvedValue({
      items: [
        {
          id: 'dir-1',
          fileName: '文档',
          fileType: 1,
          hasSubdirectories: false,
          subFilesQuantity: 0,
        },
      ],
      totalCount: 1,
    } as API.PagedResultDto1FileInfoDto);

    vi.mocked(imaging.queryFiles).mockResolvedValue({
      items: [
        {
          id: 'img-1',
          fileName: 'photo.png',
          thumbnailUrl: '/api/app/file-thumbnail/img-1',
          fileType: 2,
          byteSize: 100,
        },
        {
          id: 'txt-1',
          fileName: 'note.txt',
          thumbnailUrl: undefined,
          fileType: 2,
          byteSize: 10,
        },
      ],
      totalCount: 2,
    });
  });

  it('渲染目录树与文件表格', async () => {
    render(<FilesPage />, { wrapper: App });

    const folder = await screen.findByText('文档');
    expect(screen.getByRole('tree')).toContainElement(folder);
    expect(await screen.findByText('note.txt')).toBeInTheDocument();
    expect(screen.getByRole('table')).toBeInTheDocument();

    expect(
      screen.getByRole('columnheader', { name: 'pages.files.columns.preview' }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('columnheader', { name: 'pages.files.columns.name' }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole('columnheader', { name: 'pages.files.columns.size' }),
    ).toBeInTheDocument();

    expect(imaging.queryFiles).toHaveBeenCalled();
  });

  it('根目录上传不指定父目录，成功后重新读取文件列表', async () => {
    vi.mocked(fileManagement.uploadFile).mockResolvedValue(
      {} as API.FileInfoDto,
    );

    const { container } = render(<FilesPage />, { wrapper: App });
    await screen.findByText('note.txt');
    selectFile(container);
    await screen.findByText('pages.files.upload.success');
    await waitFor(() => expect(imaging.queryFiles).toHaveBeenCalledTimes(2));
    expect(fileManagement.uploadFile).toHaveBeenCalledTimes(1);

    const [file, parentId] = vi.mocked(fileManagement.uploadFile).mock.calls[0];
    expect(file).toBeInstanceOf(File);
    expect((file as File).name).toBe('hello.txt');
    expect(parentId).toBeUndefined();
  });

  it('超出大小限制时 beforeUpload 拦截，不调用 uploadFile', async () => {
    vi.mocked(fileManagement.getFileConfiguration).mockResolvedValue({
      maxByteSizeForEachFile: 1,
      allowOnlyConfiguredFileExtensions: false,
      fileExtensionsConfiguration: {},
    } as API.PublicFileContainerConfiguration);

    const { container } = render(<FilesPage />, { wrapper: App });
    await screen.findByText('note.txt');
    expect(fileManagement.getFileConfiguration).toHaveBeenCalled();
    selectFile(container);
    await waitFor(() =>
      expect(screen.getByText('pages.files.upload.tooLarge')).toBeVisible(),
    );
    expect(fileManagement.uploadFile).not.toHaveBeenCalled();
  });

  it('无 Create 权限时不渲染上传与新建目录按钮', async () => {
    mockAccess = { ...allPermissions, canCreateFile: false };

    render(<FilesPage />, { wrapper: App });

    await screen.findByText('note.txt');
    expect(
      screen.queryByText('pages.files.toolbar.upload'),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByText('pages.files.toolbar.newDirectory'),
    ).not.toBeInTheDocument();
  });

  it('无 Delete 权限时不渲染删除按钮', async () => {
    mockAccess = { ...allPermissions, canDeleteFile: false };

    vi.mocked(imaging.queryFiles).mockResolvedValue({
      items: [
        {
          id: 'file-1',
          thumbnailUrl: undefined,
          fileName: 'a.txt',
          fileType: 2,
          byteSize: 3,
        },
      ],
      totalCount: 1,
    });

    render(<FilesPage />, { wrapper: App });

    fireEvent.click(
      await screen.findByRole('button', { name: '更多操作 a.txt' }),
    );
    await screen.findByText('pages.files.actions.move');
    expect(
      screen.queryByText('pages.files.actions.delete'),
    ).not.toBeInTheDocument();
  });
});

describe('FileThumbnailCell', () => {
  it('有缩略图 URL 时渲染 40×40 图片', () => {
    render(
      <FileThumbnailCell
        thumbnailUrl="/api/app/file-thumbnail/img-1"
        fileName="photo.png"
      />,
    );

    const img = screen.getByRole('img', { name: 'photo.png' });
    expect(img).toBeInTheDocument();
    expect(img).toHaveAttribute('src', '/api/app/file-thumbnail/img-1');
  });

  it('无缩略图 URL 时渲染通用文件图标', () => {
    const { container } = render(<FileThumbnailCell fileName="note.txt" />);

    expect(container.querySelector('img')).toBeNull();
    expect(screen.getByRole('img', { name: 'file' })).toBeInTheDocument();
  });
});

import { UserOutlined } from '@ant-design/icons';
import { useModel } from '@umijs/max';
import { App, Avatar, Space, Typography, Upload } from 'antd';
import ImgCrop from 'antd-img-crop';
import type React from 'react';
import { getMyAvatarInfo, uploadAvatar } from '@/abp/imaging';

const MAX_AVATAR_BYTES = 5 * 1024 * 1024;

const AvatarUpload: React.FC = () => {
  const { message } = App.useApp();
  const { initialState, setInitialState } = useModel('@@initialState');
  const avatarUrl = initialState?.currentUser?.avatar;

  return (
    <Space orientation="vertical" size="small">
      <ImgCrop rotationSlider aspect={1} quality={0.9}>
        <Upload
          accept=".jpg,.jpeg,.png"
          maxCount={1}
          showUploadList={false}
          beforeUpload={(file) => {
            if (file.size > MAX_AVATAR_BYTES) {
              message.error('图片不能超过 5 MB');
              return Upload.LIST_IGNORE;
            }
            return true;
          }}
          customRequest={async ({ file, onSuccess, onError }) => {
            try {
              await uploadAvatar(file as File);
              const info = await getMyAvatarInfo();
              setInitialState((state) =>
                state?.currentUser
                  ? {
                      ...state,
                      currentUser: {
                        ...state.currentUser,
                        avatar: info.avatarUrl || undefined,
                      },
                    }
                  : state,
              );
              message.success('头像已更新');
              onSuccess?.({});
            } catch (error) {
              onError?.(error as Error);
            }
          }}
        >
          <Avatar
            size={96}
            src={avatarUrl}
            icon={<UserOutlined />}
            style={{ cursor: 'pointer' }}
          />
        </Upload>
      </ImgCrop>
      <Typography.Text type="secondary">
        点击头像更换（支持 jpg/png，最大 5 MB）
      </Typography.Text>
    </Space>
  );
};

export default AvatarUpload;

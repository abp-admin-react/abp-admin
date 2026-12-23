import { ModalForm, ProFormText } from '@ant-design/pro-components';
import { useIntl } from '@umijs/max';
import { Button } from 'antd';
import type React from 'react';

const RenameAction: React.FC<{
  file: API.FileInfoDto;
  onRenamed: () => void;
  onRename: (file: API.FileInfoDto, fileName: string) => Promise<void>;
}> = ({ file, onRenamed, onRename }) => {
  const intl = useIntl();

  return (
    <ModalForm
      key="rename"
      title={intl.formatMessage(
        { id: 'pages.files.rename.title' },
        { name: file.fileName },
      )}
      trigger={
        <Button type="link" size="small">
          {intl.formatMessage({ id: 'pages.files.actions.rename' })}
        </Button>
      }
      modalProps={{ destroyOnHidden: true }}
      width={420}
      initialValues={{ fileName: file.fileName }}
      onFinish={async (values: { fileName?: string }) => {
        if (!file.id || !values.fileName) return false;
        await onRename(file, values.fileName);
        onRenamed();
        return true;
      }}
    >
      <ProFormText
        name="fileName"
        label={intl.formatMessage({ id: 'pages.files.rename.label' })}
        rules={[
          {
            required: true,
            message: intl.formatMessage({ id: 'pages.files.rename.required' }),
          },
        ]}
      />
    </ModalForm>
  );
};

export default RenameAction;

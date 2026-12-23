import {
  ModalForm,
  ProFormText,
  ProFormTextArea,
} from '@ant-design/pro-components';
import { useQueryClient } from '@tanstack/react-query';
import { App } from 'antd';
import type React from 'react';
import {
  type DataDictionaryListItem,
  createDataDictionary,
  type DataDictionaryView,
  getDataDictionaryByCode,
  saveDataDictionaryItems,
} from '@/abp/dataDictionary';
import { dictionaryQueryKey } from '@/hooks/useDictionary';

interface DictionaryFormProps {
  title: string;
  trigger: React.ReactElement;
  initialValues?: DataDictionaryListItem;
  onSuccess: () => void;
}

const DictionaryForm: React.FC<DictionaryFormProps> = ({
  title,
  trigger,
  initialValues,
  onSuccess,
}) => {
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const isEdit = !!initialValues?.id;

  return (
    <ModalForm
      title={title}
      trigger={trigger}
      initialValues={{
        code: initialValues?.code,
        displayText: initialValues?.displayText,
        description: initialValues?.description,
      }}
      onFinish={async (values) => {
        try {
          let saved: DataDictionaryView;
          if (isEdit && initialValues?.code) {
            const view = await getDataDictionaryByCode(initialValues.code);
            if (!view) {
              throw new Error('字典已被删除，请刷新列表');
            }
            saved = await saveDataDictionaryItems(initialValues.code, {
              displayText: values.displayText,
              description: values.description,
              items: (view.items ?? []).map((it) => ({
                code: it.code ?? '',
                displayText: it.displayText ?? '',
                description: it.description,
                tagType: it.tagType,
              })),
            });
          } else {
            saved = await createDataDictionary({
              code: values.code,
              displayText: values.displayText,
              description: values.description,
            });
          }
          const queryKey = dictionaryQueryKey(saved.code);
          await queryClient.cancelQueries({ queryKey });
          queryClient.setQueryData(queryKey, saved);
          message.success(isEdit ? '已保存' : '已创建');
          onSuccess();
          return true;
        } catch (e) {
          message.error(
            e instanceof Error && e.message
              ? e.message
              : '保存失败，请检查输入后重试',
          );
          return false;
        }
      }}
    >
      <ProFormText
        name="code"
        label="编码"
        disabled={isEdit}
        rules={[{ required: true, message: '请输入编码' }]}
        tooltip="编码是代码与前端消费字典的键，创建后不可改"
      />
      <ProFormText
        name="displayText"
        label="显示名"
        rules={[{ required: true, message: '请输入显示名' }]}
      />
      <ProFormTextArea name="description" label="描述" />
    </ModalForm>
  );
};

export default DictionaryForm;

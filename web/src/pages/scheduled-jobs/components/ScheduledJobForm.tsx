import {
  ModalForm,
  ProFormSelect,
  ProFormSwitch,
  ProFormText,
  ProFormTextArea,
} from '@ant-design/pro-components';
import { Form } from 'antd';
import type React from 'react';
import type { JobTypeOption, ScheduledJob } from '@/abp/scheduledJobs';
import CronInput from './CronInput';

interface ScheduledJobFormProps {
  title: string;
  trigger: React.ReactElement;
  jobTypes: JobTypeOption[];
  initialValues?: Partial<ScheduledJob>;
  onFinish: (values: {
    name: string;
    jobType?: string;
    cronExpression: string;
    isEnabled?: boolean;
    description?: string;
    payload?: string;
  }) => Promise<boolean>;
}

const ScheduledJobForm: React.FC<ScheduledJobFormProps> = ({
  title,
  trigger,
  jobTypes,
  initialValues,
  onFinish,
}) => {
  const [form] = Form.useForm();
  const isEdit = !!initialValues?.id;

  return (
    <ModalForm
      title={title}
      trigger={trigger}
      form={form}
      modalProps={{ destroyOnHidden: true }}
      initialValues={{ isEnabled: false, ...initialValues }}
      onFinish={async (values) => {
        const ok = await onFinish(values as never);
        if (ok) {
          form.resetFields();
        }
        return ok;
      }}
    >
      <ProFormText
        name="name"
        label="名称"
        rules={[{ required: true, message: '请输入名称' }]}
      />
      <ProFormSelect
        name="jobType"
        label="作业类型"
        disabled={isEdit}
        rules={[{ required: true, message: '请选择作业类型' }]}
        options={jobTypes.map((t) => ({
          label: t.displayName,
          value: t.jobType,
        }))}
      />
      <Form.Item
        name="cronExpression"
        label="cron 表达式"
        rules={[{ required: true, message: '请输入 cron 表达式' }]}
      >
        <CronInput />
      </Form.Item>
      <ProFormSwitch name="isEnabled" label="启用" />
      <ProFormTextArea
        name="description"
        label="备注"
        placeholder="说明作业的用途、处理范围和需要留意的结果"
        fieldProps={{ maxLength: 512, rows: 2 }}
      />
      <ProFormTextArea
        name="payload"
        label="参数（JSON，可选）"
        fieldProps={{ rows: 2 }}
      />
    </ModalForm>
  );
};

export default ScheduledJobForm;

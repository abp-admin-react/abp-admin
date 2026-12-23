import { FilterOutlined, MinusOutlined, PlusOutlined } from '@ant-design/icons';
import { Alert, Button, Drawer, Flex, Input, Select, Space } from 'antd';
import { useState } from 'react';
import type { GridCondition } from '@/abp/gridQuery';
import { type Filters, operationLabels, operators } from './fields';
import { type FilterColumn, inputHint } from './validation';

function blank(field: FilterColumn): GridCondition {
  return { op: operators(field)[0], value: '' };
}

function Condition({
  column,
  condition,
  onChange,
  label,
  children,
}: {
  column: FilterColumn;
  condition: GridCondition;
  onChange: (next: GridCondition) => void;
  label: string;
  children?: React.ReactNode;
}) {
  const input = (key: 'value' | 'valueTo') => (
    <Input
      aria-label={key === 'value' ? label : `${label}上限`}
      type={column.kind === 'date' ? 'date' : 'text'}
      placeholder={
        condition.op === 'between'
          ? key === 'value'
            ? '下限'
            : '上限'
          : '请输入'
      }
      value={condition[key] ?? ''}
      maxLength={512}
      allowClear
      onChange={(e) => onChange({ ...condition, [key]: e.target.value })}
    />
  );
  return (
    <Flex vertical gap={6}>
      <Flex gap={6} align="center">
        <Select
          aria-label={`${label}匹配方式`}
          value={condition.op}
          style={{ minWidth: 106 }}
          options={operators(column).map((value) => ({
            value,
            label: operationLabels[value],
          }))}
          onChange={(op) => onChange({ op, value: condition.value })}
        />
        {input('value')}
        {children}
      </Flex>
      {condition.op === 'between' && input('valueTo')}
    </Flex>
  );
}

export default function FiltersButton({
  name,
  fields,
  value,
  onChange,
}: {
  name: string;
  fields: FilterColumn[];
  value: Filters;
  onChange: (filters: Filters) => void;
}) {
  const [open, setOpen] = useState(false);
  const [draft, setDraft] = useState<Filters>([]);
  const [error, setError] = useState<string>();
  const update = (group: Filters[number]) => {
    setError(undefined);
    setDraft((old) => [
      ...old.filter((item) => item.field !== group.field),
      group,
    ]);
  };
  const apply = () => {
    const filters: Filters = [];
    for (const column of fields) {
      const group = draft.find((g) => g.field === column.field);
      if (!group) continue;
      const conditions = group.conditions
        .map((c) => ({
          ...c,
          value: c.value.trim(),
          ...(c.op === 'between' ? { valueTo: c.valueTo?.trim() } : {}),
        }))
        .filter((c) => c.value || c.valueTo);
      if (
        conditions.some((c) => c.op === 'between' && (!c.value || !c.valueTo))
      ) {
        setError(`请填写「${column.label}」的完整范围。`);
        return;
      }
      if (conditions.length) filters.push({ ...group, conditions });
    }
    const hint = inputHint({ filters }, fields);
    if (hint) {
      setError(hint);
      return;
    }
    if (JSON.stringify(filters) !== JSON.stringify(value)) onChange(filters);
    setOpen(false);
  };
  return (
    <>
      <Button
        aria-expanded={open}
        aria-haspopup="dialog"
        icon={<FilterOutlined aria-hidden />}
        color={value.length ? 'primary' : 'default'}
        variant="outlined"
        onClick={() => {
          setDraft(value);
          setError(undefined);
          setOpen(true);
        }}
      >
        筛选{value.length > 0 && `（${value.length}）`}
      </Button>
      <Drawer
        title={`${name}筛选`}
        open={open}
        onClose={() => setOpen(false)}
        size={420}
        destroyOnHidden
        footer={
          <Flex align="center" justify="space-between" gap={8}>
            <Button
              type="link"
              onClick={() => {
                setDraft([]);
                setError(undefined);
              }}
            >
              重置
            </Button>
            <Space>
              <Button onClick={() => setOpen(false)}>取消</Button>
              <Button type="primary" onClick={apply}>
                应用筛选
              </Button>
            </Space>
          </Flex>
        }
      >
        <Flex vertical gap={18}>
          {fields.map((column) => {
            const { field, label = field } = column;
            const group = draft.find((g) => g.field === field) ?? {
              field,
              join: 'and' as const,
              conditions: [blank(column)],
            };
            if (column.choices) {
              const options = Object.entries(column.choices).map(
                ([value, label]) => ({ value, label }),
              );
              const multiple = options.length > 2;
              const selected = group.conditions
                .map((c) => c.value)
                .filter(Boolean);
              return (
                <Flex vertical gap={6} key={field}>
                  <span>{label}</span>
                  <Select
                    aria-label={label}
                    placeholder="全部"
                    allowClear
                    options={options}
                    {...(multiple
                      ? {
                          mode: 'multiple' as const,
                          maxCount: 16,
                          value: selected,
                        }
                      : { value: selected[0] })}
                    onChange={(value: string | string[] | undefined) => {
                      const values = Array.isArray(value)
                        ? value
                        : value
                          ? [value]
                          : [];
                      update({
                        field,
                        join: values.length > 1 ? 'or' : 'and',
                        conditions: values.map((value) => ({
                          op: 'eq',
                          value,
                        })),
                      });
                    }}
                  />
                </Flex>
              );
            }
            const [first, second] = group.conditions;
            return (
              <Flex vertical gap={6} key={field}>
                <span>{label}</span>
                <Condition
                  column={column}
                  label={label}
                  condition={first}
                  onChange={(next) =>
                    update({
                      ...group,
                      conditions: second ? [next, second] : [next],
                    })
                  }
                >
                  {!second && (
                    <Button
                      type="text"
                      aria-label={`添加${label}条件`}
                      title="添加同列条件"
                      icon={<PlusOutlined />}
                      onClick={() =>
                        update({ ...group, conditions: [first, blank(column)] })
                      }
                    />
                  )}
                </Condition>
                {second && (
                  <>
                    <Select
                      size="small"
                      style={{ width: 86 }}
                      aria-label={`${label}条件关系`}
                      options={[
                        { value: 'and', label: '并且' },
                        { value: 'or', label: '或者' },
                      ]}
                      value={group.join}
                      onChange={(join) => update({ ...group, join })}
                    />
                    <Condition
                      column={column}
                      label={`${label}第二条件`}
                      condition={second}
                      onChange={(next) =>
                        update({ ...group, conditions: [first, next] })
                      }
                    >
                      <Button
                        type="text"
                        aria-label={`移除${label}第二条件`}
                        icon={<MinusOutlined />}
                        onClick={() =>
                          update({ ...group, conditions: [first] })
                        }
                      />
                    </Condition>
                  </>
                )}
              </Flex>
            );
          })}
          {error && <Alert type="warning" showIcon title={error} />}
        </Flex>
      </Drawer>
    </>
  );
}

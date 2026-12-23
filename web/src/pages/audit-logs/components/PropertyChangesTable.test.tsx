import { fireEvent, render, screen } from '@testing-library/react';
import { expect, it } from 'vitest';
import PropertyChangesTable from './PropertyChangesTable';

it('少量变更直接对照，不重复展示工具栏和分页', () => {
  const { container } = render(
    <PropertyChangesTable
      propertyChanges={[
        { propertyName: '名称', originalValue: '旧值', newValue: '新值' },
      ]}
    />,
  );
  expect(screen.getByRole('table', { name: '属性变更' })).toBeVisible();
  expect(screen.getByText('旧值')).toBeVisible();
  expect(screen.queryByLabelText('搜索属性变更')).toBeNull();
  expect(container.querySelector('.ant-pagination')).toBeNull();
});
it('长明细按原值或新值查找，重名或缺少名称仍可区分', () => {
  const changes = Array.from({ length: 11 }, (_, i) => ({
    propertyName: i % 2 ? '名称' : undefined,
    originalValue: `before-${i}`,
    newValue: `after-${i}`,
  }));
  render(<PropertyChangesTable propertyChanges={changes} />);
  const input = screen.getByLabelText('搜索属性变更');
  fireEvent.change(input, { target: { value: 'BEFORE-7' } });
  expect(screen.getByText('after-7')).toBeVisible();
  expect(screen.queryByText('after-8')).toBeNull();
  fireEvent.change(input, { target: { value: 'after-8' } });
  expect(screen.getByText('before-8')).toBeVisible();
});

it('长明细按原生分页展示，搜索可以直接命中其他页的数据', async () => {
  const changes = Array.from({ length: 23 }, (_, i) => ({
    propertyName: `字段-${i}`,
  }));
  render(<PropertyChangesTable propertyChanges={changes} />);
  expect(screen.queryByText('字段-22')).toBeNull();
  fireEvent.click(screen.getByText('2', { selector: 'a' }));
  await screen.findByText('字段-22');
  fireEvent.change(screen.getByLabelText('搜索属性变更'), {
    target: { value: '字段-0' },
  });
  expect(await screen.findByText('字段-0')).toBeVisible();
  expect(screen.queryByText('字段-22')).toBeNull();
});

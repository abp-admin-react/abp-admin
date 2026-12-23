import { BellOutlined, CheckOutlined } from '@ant-design/icons';
import {
  useInfiniteQuery,
  useMutation,
  useQuery,
  useQueryClient,
} from '@tanstack/react-query';
import { useIntl } from '@umijs/max';
import { Badge, Button, Drawer, Empty, Listy, Spin, Tooltip } from 'antd';
import dayjs from 'dayjs';
import relativeTime from 'dayjs/plugin/relativeTime';
import { useEffect, useState } from 'react';

import {
  isRealTimeAvailable,
  onRealTimeAvailabilityChange,
} from '@/abp/signalr';
import {
  getMyNotifications,
  getMyUnreadCount,
  markAllMyNotificationsAsRead,
  myNotificationsQueryKey,
} from './service';

dayjs.extend(relativeTime);

const PAGE_SIZE = 20;

const UNREAD_POLL_INTERVAL_MS = 30_000;

export default function NotificationBell() {
  const intl = useIntl();
  const [open, setOpen] = useState(false);
  const [realTime, setRealTime] = useState(isRealTimeAvailable());
  const queryClient = useQueryClient();

  useEffect(() => {
    const off = onRealTimeAvailabilityChange(setRealTime);
    return () => {
      off();
    };
  }, []);

  const { data: unread } = useQuery({
    queryKey: [...myNotificationsQueryKey, 'unread-count'],
    queryFn: getMyUnreadCount,
    refetchInterval: realTime ? false : UNREAD_POLL_INTERVAL_MS,
    refetchOnWindowFocus: true,
  });

  const { data, isLoading, fetchNextPage, hasNextPage, isFetchingNextPage } =
    useInfiniteQuery({
      queryKey: [...myNotificationsQueryKey, 'list'],
      queryFn: ({ pageParam }) =>
        getMyNotifications({ skipCount: pageParam, maxResultCount: PAGE_SIZE }),
      initialPageParam: 0,
      getNextPageParam: (lastPage, allPages) => {
        const loaded = allPages.reduce((n, p) => n + (p.items?.length ?? 0), 0);
        return loaded < (lastPage.totalCount ?? 0) ? loaded : undefined;
      },
      enabled: open,
    });

  const markAllMutation = useMutation({
    mutationFn: markAllMyNotificationsAsRead,
    onSuccess: () => {
      queryClient.setQueryData([...myNotificationsQueryKey, 'unread-count'], {
        count: 0,
      });
      queryClient.invalidateQueries({ queryKey: myNotificationsQueryKey });
    },
  });

  const items = data?.pages.flatMap((p) => p.items ?? []) ?? [];

  return (
    <>
      <Tooltip
        title={
          realTime
            ? intl.formatMessage({ id: 'component.notification.bell' })
            : intl.formatMessage({ id: 'component.notification.bell.polling' })
        }
      >
        <Badge count={unread?.count ?? 0} size="small" overflowCount={99}>
          <Button
            type="text"
            aria-label="notifications"
            icon={<BellOutlined />}
            onClick={() => setOpen(true)}
          />
        </Badge>
      </Tooltip>
      <Drawer
        title={intl.formatMessage({
          id: 'component.notification.drawer.title',
        })}
        size={420}
        open={open}
        onClose={() => setOpen(false)}
        extra={
          items.length > 0 ? (
            <Button
              size="small"
              icon={<CheckOutlined />}
              loading={markAllMutation.isPending}
              onClick={() => markAllMutation.mutate()}
            >
              {intl.formatMessage({ id: 'component.notification.markAllRead' })}
            </Button>
          ) : null
        }
      >
        {items.length > 0 || isLoading ? (
          <Spin spinning={!!isLoading}>
            <Listy
              rowKey="id"
              items={items}
              virtual={false}
              itemRender={(item) => (
                <div
                  style={{
                    padding: '12px 0',
                    borderBottom: '1px solid #f0f0f0',
                  }}
                >
                  <div style={{ color: 'rgba(0,0,0,0.88)', fontSize: 14 }}>
                    {!item.isRead && <Badge status="processing" />} {item.title}
                  </div>
                  <div style={{ color: 'rgba(0,0,0,0.45)', fontSize: 14 }}>
                    <div>{item.body}</div>
                    <div style={{ fontSize: 12 }}>
                      {dayjs(item.creationTime).fromNow()}
                    </div>
                  </div>
                </div>
              )}
            />
            {hasNextPage ? (
              <div style={{ textAlign: 'center', marginTop: 12 }}>
                <Button
                  size="small"
                  loading={isFetchingNextPage}
                  onClick={() => fetchNextPage()}
                >
                  {intl.formatMessage({
                    id: 'component.notification.loadMore',
                  })}
                </Button>
              </div>
            ) : null}
          </Spin>
        ) : (
          <Empty
            description={intl.formatMessage({
              id: 'component.notification.empty',
            })}
          />
        )}
      </Drawer>
    </>
  );
}

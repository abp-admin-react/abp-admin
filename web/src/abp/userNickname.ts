export type NicknameProperties = { Nickname?: string | null };

type UserIdentity = {
  userName: string;
  email?: string | null;
  canViewContact?: boolean;
  id: string;
  nickname?: string | null;
  extraProperties?: NicknameProperties;
};

export function getNickname(
  user: Pick<UserIdentity, 'nickname' | 'extraProperties'>,
) {
  return user.nickname ?? user.extraProperties?.Nickname ?? undefined;
}

export function userDisplayName(user: UserIdentity) {
  const nickname = getNickname(user);
  if (nickname) return nickname;
  return /^[^@\r\n]+@[^@\r\n]+$/.test(user.userName.trim()) || !user.userName
    ? '未设置昵称'
    : user.userName;
}

export function userOptionLabel(user: UserIdentity) {
  const name = userDisplayName(user);
  const identifier =
    user.canViewContact !== false && user.email && !user.email.includes('*')
      ? user.email
      : user.id;
  return name === identifier ? name : `${name} (${identifier})`;
}

export function userOption(user: UserIdentity) {
  return { label: userOptionLabel(user), value: user.id };
}

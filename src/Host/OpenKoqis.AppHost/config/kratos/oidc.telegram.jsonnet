local claims = {
  preferred_username: '',
  nickname: '',
} + std.extVar('claims');

local login =
  if std.length(claims.preferred_username) >= 3 then claims.preferred_username
  else if std.length(claims.nickname) >= 3 then claims.nickname
  else 'tg_' + claims.sub;

{
  identity: {
    traits: {
      login: login,
    },
  },
}

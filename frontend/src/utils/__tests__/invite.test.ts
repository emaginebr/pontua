import { extractInviteToken } from "../invite";

const TOKEN = "k7Qm2xR9vLp4abcdEFGH_-12";

describe("extractInviteToken (feature 009, T024)", () => {
  it.each([
    [`https://pontua.app/invite/${TOKEN}`],
    [`pontua.app/invite/${TOKEN}?x=1`],
    [`/invite/${TOKEN}#frag`],
    [`https://pontua.app/convite/${TOKEN}`],
    [`pontua.app/convite/${TOKEN}/`],
    [`  ${TOKEN}  `],
  ])("aceita %s", (input) => {
    expect(extractInviteToken(input)).toBe(TOKEN);
  });

  it.each([[""], ["   "], ["curto"], ["https://pontua.app/outra/" + TOKEN], ["/invite/abc"], ["token com espaço e ponto."]])(
    "recusa %s",
    (input) => {
      expect(extractInviteToken(input)).toBeNull();
    },
  );
});

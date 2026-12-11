import { isInternalPath } from "../isInternalPath";

describe("isInternalPath", () => {
  it.each(["/", "/app", "/app/teams?team=3&q=ana", "/company/plan?period=yearly", "/history#top"])(
    "aceita o caminho interno %s",
    (path) => {
      expect(isInternalPath(path)).toBe(true);
    },
  );

  it.each([
    "//evil.example",
    "/\\evil.example",
    "/\tevil",
    "/\n/evil.example",
    "http://evil.example",
    "https://evil.example/app",
    "javascript:alert(1)",
    "app",
    "",
    " /app",
  ])("recusa %j", (path) => {
    expect(isInternalPath(path)).toBe(false);
  });

  it("recusa valores que não são texto", () => {
    expect(isInternalPath(null)).toBe(false);
    expect(isInternalPath(undefined)).toBe(false);
    expect(isInternalPath(42)).toBe(false);
    expect(isInternalPath({ pathname: "/app" })).toBe(false);
  });
});

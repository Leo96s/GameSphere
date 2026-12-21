import { beforeEach, describe, expect, it } from "vitest"
import { setLocale } from "@/i18n"
import { getLinkedProviderIds, socialAuthError } from "./socialAuthFeedback"

describe("socialAuthError", () => {
  beforeEach(() => setLocale("en"))

  it("returns null when the user closed the popup", () => {
    expect(socialAuthError({ code: "auth/popup-closed-by-user" })).toBeNull()
    expect(socialAuthError({ code: "auth/cancelled-popup-request" })).toBeNull()
  })

  it.each([
    ["auth/account-exists-with-different-credential", /another way to sign in/],
    ["auth/credential-already-in-use", /already connected/],
    ["auth/popup-blocked", /Allow pop-ups/],
  ])("explains %s", (code, text) => expect(socialAuthError({ code })).toMatch(text))

  it("shows only the Firebase error code for unknown errors", () => {
    const text = socialAuthError({ code: "auth/network-request-failed", message: "secret" })
    expect(text).toContain("auth/network-request-failed")
    expect(text).not.toContain("secret")
  })

  it("does not expose other error codes or messages", () => {
    expect(socialAuthError({ code: "ERR_BAD_REQUEST", message: "boom" })).toBe("Something failed on our side. Try again.")
    expect(socialAuthError(undefined)).toBe("Something failed on our side. Try again.")
  })
})

describe("getLinkedProviderIds", () => {
  const firebaseUser = {
    email: "person@example.com",
    providerData: [{ providerId: "google.com" }, { providerId: "github.com" }],
  }

  it("returns the linked provider ids when the email matches (case-insensitively)", () => {
    expect(getLinkedProviderIds(firebaseUser, "Person@Example.com")).toEqual(["google.com", "github.com"])
  })

  it("returns an empty list when the email does not match", () => {
    expect(getLinkedProviderIds(firebaseUser, "someone-else@example.com")).toEqual([])
  })

  it("returns an empty list when there is no firebase user or expected email", () => {
    expect(getLinkedProviderIds(null, "person@example.com")).toEqual([])
    expect(getLinkedProviderIds(firebaseUser, undefined)).toEqual([])
  })
})

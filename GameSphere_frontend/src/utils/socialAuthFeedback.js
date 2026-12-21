import { accountError } from "@/services/accountErrors"
import { t } from "@/i18n"

/**
 * Text for a failed sign-in with Google or GitHub. Returns null when there is nothing to say,
 * because the user closed the window.
 */
export function socialAuthError(error) {
  switch (error?.code) {
    case "auth/popup-closed-by-user":
    case "auth/cancelled-popup-request":
      return null
    case "auth/account-exists-with-different-credential":
      return t("account.errors.otherMethod")
    case "auth/credential-already-in-use":
      return t("account.errors.alreadyLinked")
    case "auth/popup-blocked":
      return t("account.errors.popupBlocked")
    default:
      return typeof error?.code === "string" && error.code.startsWith("auth/")
        ? t("account.errors.provider", { code: error.code })
        : accountError("social", error)
  }
}

/**
 * Returns the Firebase provider ids (e.g. "google.com", "github.com") linked
 * to firebaseUser, but only when its email matches expectedEmail — guards
 * against showing linked-provider state from an unrelated cached Firebase
 * session.
 */
export function getLinkedProviderIds(firebaseUser, expectedEmail) {
  if (!firebaseUser || !expectedEmail) return []
  if (firebaseUser.email?.toLowerCase() !== expectedEmail.toLowerCase()) return []
  return firebaseUser.providerData.map((provider) => provider.providerId)
}

export type RecoveryKind = "password" | "account"

/** The email goes from the first step to the second without appearing in the address. */
export const RECOVERY = {
  password: { emailKey: "passwordRecoveryEmail", requestPath: "/forgetPassword/sentCode", codePath: "/forgetPassword/resetPassword" },
  account: { emailKey: "accountRecoveryEmail", requestPath: "/recoverAccount/sentCode", codePath: "/recoverAccount/recover" },
}

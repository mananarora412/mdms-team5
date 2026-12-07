import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useParams, useSearchParams } from "react-router-dom";
import { KeyRound } from "lucide-react";
import { BrandMark } from "../../../shared/layout/BrandMark";
import { Button } from "../../../shared/components/ui/button";
import { PasswordInput } from "../../../shared/components/ui/password-input";
import { Label } from "../../../shared/components/ui/label";
import { ROUTES } from "../../../app/routePaths";
import { ThemeToggle } from "../../../shared/theme";
import { formatAuthErrorMessage, resetPassword, setupPassword } from "../services/authService";

export default function ResetPasswordPage() {
  const { t } = useTranslation();
  const { token } = useParams<{ token: string }>();
  const [searchParams] = useSearchParams();
  const isSetupMode = searchParams.get("mode")?.toLowerCase() === "setup";

  const [password, setPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [errors, setErrors] = useState<{ password?: string; confirmPassword?: string }>({});
  const [submitted, setSubmitted] = useState(false);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [statusMessage, setStatusMessage] = useState<{ type: "success" | "error"; text: string } | null>(null);

  const validate = () => {
    const newErrors: { password?: string; confirmPassword?: string } = {};

    if (!password) {
      newErrors.password = t("auth.validation.newPasswordRequired");
    } else if (password.length < 8) {
      newErrors.password = t("auth.validation.passwordMinLength");
    }

    if (!confirmPassword) {
      newErrors.confirmPassword = t("auth.validation.confirmPasswordRequired");
    } else if (password !== confirmPassword) {
      newErrors.confirmPassword = t("auth.validation.passwordsDoNotMatch");
    }

    setErrors(newErrors);
    return Object.keys(newErrors).length === 0;
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitted(true);
    setStatusMessage(null);

    if (!token) {
      setStatusMessage({ type: "error", text: t("auth.validation.invalidToken") });
      return;
    }

    if (!validate()) {
      return;
    }

    setIsSubmitting(true);
    try {
      const response = isSetupMode
        ? await setupPassword({ token, newPassword: password })
        : await resetPassword({ token, newPassword: password });
      setStatusMessage({ type: "success", text: response.message });
      setPassword("");
      setConfirmPassword("");
    } catch (err) {
      setStatusMessage({ type: "error", text: formatAuthErrorMessage(err) });
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <div className="relative flex min-h-screen items-center justify-center bg-background px-4 py-12">
      <div className="fixed right-4 top-4 z-10 sm:right-6 sm:top-6">
        <ThemeToggle />
      </div>

      <div className="w-full max-w-[420px] space-y-6 animate-rise">
        <div className="flex flex-col items-center text-center">
          <div className="mb-3 flex items-center gap-2">
            <BrandMark className="size-8" />
            <span className="text-xl font-bold tracking-tight text-foreground">MDMS</span>
          </div>
          <span className="eyebrow">{t("auth.accountSecurity")}</span>
        </div>

        <div className="rounded-2xl border border-border bg-card p-6 shadow-card sm:p-7">
          <div>
            <div className="mb-5 text-center">
              <div className="mx-auto mb-3 flex size-12 items-center justify-center rounded-xl border border-primary/20 bg-primary/10 text-primary shadow-sm">
                <KeyRound className="size-6" />
              </div>
              <h1 className="text-xl font-bold tracking-tight text-foreground">
                {isSetupMode ? t("auth.completeSetupTitle") : t("auth.setNewPasswordTitle")}
              </h1>
              <p className="mt-1 text-xs text-muted-foreground">
                {t("auth.createSecurePassword")}
              </p>
            </div>

            {statusMessage && (
              <div
                role="status"
                className={
                  statusMessage.type === "success"
                    ? "mb-4 rounded-xl border border-success/30 bg-success-soft px-3.5 py-2.5 text-xs text-foreground"
                    : "mb-4 rounded-xl border border-destructive/30 bg-destructive/10 px-3.5 py-2.5 text-xs text-destructive"
                }
              >
                {statusMessage.text}
              </div>
            )}

            <form onSubmit={handleSubmit} noValidate className="space-y-4">
              <div className="space-y-1.5">
                <Label htmlFor="reset-new-password">{t("auth.newPassword")}</Label>
                <PasswordInput
                  id="reset-new-password"
                  placeholder={t("auth.newPasswordPlaceholder")}
                  value={password}
                  error={Boolean(errors.password)}
                  onChange={(e) => {
                    setPassword(e.target.value);
                    setStatusMessage(null);
                    if (submitted) {
                      setErrors((prev) => ({ ...prev, password: undefined }));
                    }
                  }}
                />
                {errors.password && (
                  <p className="text-[12px] font-medium text-destructive">{errors.password}</p>
                )}
              </div>

              <div className="space-y-1.5">
                <Label htmlFor="reset-confirm-password">{t("auth.confirmPassword")}</Label>
                <PasswordInput
                  id="reset-confirm-password"
                  placeholder={t("auth.confirmPasswordPlaceholder")}
                  value={confirmPassword}
                  error={Boolean(errors.confirmPassword)}
                  onChange={(e) => {
                    setConfirmPassword(e.target.value);
                    setStatusMessage(null);
                    if (submitted) {
                      setErrors((prev) => ({ ...prev, confirmPassword: undefined }));
                    }
                  }}
                />
                {errors.confirmPassword && (
                  <p className="text-[12px] font-medium text-destructive">{errors.confirmPassword}</p>
                )}
              </div>

              <div className="space-y-1 rounded-lg bg-surface p-3 text-[11.5px] text-muted-foreground">
                <p className="font-medium text-foreground">{t("auth.passwordRequirementsTitle")}</p>
                <ul className="list-disc space-y-0.5 pl-4">
                  <li>{t("auth.passwordRequirementMinLength")}</li>
                  <li>{t("auth.passwordRequirementMatch")}</li>
                </ul>
              </div>

              <Button type="submit" className="w-full" disabled={isSubmitting}>
                {isSubmitting ? t("common.saving") : isSetupMode ? t("auth.activateAccount") : t("auth.updatePassword")}
              </Button>
            </form>

            <div className="mt-4 text-center">
              <Link
                to={ROUTES.LOGIN}
                className="text-xs text-muted-foreground transition-soft hover:text-foreground"
              >
                {t("common.backToLogin")}
              </Link>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}

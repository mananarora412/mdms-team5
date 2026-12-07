import React, { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router-dom";
import { ArrowLeft, Mail } from "lucide-react";
import { BrandMark } from "../../../shared/layout/BrandMark";
import { Button } from "../../../shared/components/ui/button";
import { Input } from "../../../shared/components/ui/input";
import { Label } from "../../../shared/components/ui/label";
import { ROUTES } from "../../../app/routePaths";
import { ThemeToggle } from "../../../shared/theme";
import { forgotPassword, formatAuthErrorMessage } from "../services/authService";

export default function ForgotPasswordPage() {
  const { t } = useTranslation();
  const [email, setEmail] = useState("");
  const [error, setError] = useState<string | undefined>();
  const [submitted, setSubmitted] = useState(false);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [statusMessage, setStatusMessage] = useState<{ type: "success" | "error"; text: string } | null>(null);

  const validate = () => {
    const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    if (!email.trim()) {
      setError(t("auth.validation.emailRequired"));
      return false;
    }
    if (!emailRegex.test(email.trim())) {
      setError(t("auth.validation.emailInvalid"));
      return false;
    }
    setError(undefined);
    return true;
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitted(true);
    setStatusMessage(null);
    if (!validate()) {
      return;
    }

    setIsSubmitting(true);
    try {
      const response = await forgotPassword({ email, clientApp: "react" });
      setStatusMessage({ type: "success", text: response.message });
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
          <span className="eyebrow">{t("auth.passwordRecovery")}</span>
        </div>

        <div className="rounded-2xl border border-border bg-card p-6 shadow-card sm:p-7">
          <div>
            <div className="mb-5 text-center">
              <div className="mx-auto mb-3 flex size-11 items-center justify-center rounded-xl border border-primary/20 bg-primary/10 text-primary">
                <Mail className="size-5" />
              </div>
              <h1 className="text-xl font-bold tracking-tight text-foreground">{t("auth.forgotTitle")}</h1>
              <p className="mt-1.5 text-xs leading-relaxed text-muted-foreground">
                {t("auth.forgotSubtitle")}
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
                <Label htmlFor="forgot-email">{t("auth.emailAddress")}</Label>
                <Input
                  id="forgot-email"
                  type="email"
                  placeholder={t("auth.emailPlaceholder")}
                  autoComplete="email"
                  value={email}
                  error={Boolean(error)}
                  onChange={(e) => {
                    setEmail(e.target.value);
                    setStatusMessage(null);
                    if (submitted) setError(undefined);
                  }}
                />
                {error && (
                  <p className="text-[12px] font-medium text-destructive">{error}</p>
                )}
              </div>

              <Button type="submit" className="w-full" disabled={isSubmitting}>
                {isSubmitting ? t("auth.sending") : t("auth.sendResetLink")}
              </Button>
            </form>

            <div className="mt-5 text-center">
              <Link
                to={ROUTES.LOGIN}
                className="inline-flex items-center gap-1.5 text-xs text-muted-foreground transition-soft hover:text-foreground"
              >
                <ArrowLeft className="size-3.5" />
                {t("common.backToLogin")}
              </Link>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}

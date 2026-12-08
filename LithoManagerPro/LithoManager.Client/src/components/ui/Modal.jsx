import { X } from 'lucide-react'
import { useId } from 'react'
import { Button } from './Button.jsx'
import styles from './Modal.module.css'

/** Dialog shell for forms and confirmations. */
export function Modal({
  title,
  subtitle,
  isBusy = false,
  onClose,
  children,
}) {
  const titleId = useId()

  return (
    <div className={styles.overlay}>
      <section
        className={styles.modal}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
      >
        <div className={styles.header}>
          <div>
            <h2 id={titleId}>{title}</h2>
            {subtitle ? <p>{subtitle}</p> : null}
          </div>
          <Button
            variant="ghost"
            size="small"
            aria-label="Cerrar"
            disabled={isBusy}
            onClick={onClose}
          >
            <X size={18} aria-hidden="true" />
          </Button>
        </div>
        <div className={styles.body}>{children}</div>
      </section>
    </div>
  )
}

export function FormField({ id, label, hint, error, children }) {
  return (
    <div className={styles.field}>
      <label className={styles.label} htmlFor={id}>
        {label}
      </label>
      {children}
      {error ? (
        <span className={styles.errorText}>{error}</span>
      ) : hint ? (
        <span className={styles.hint}>{hint}</span>
      ) : null}
    </div>
  )
}

export function FormActions({
  isSaving,
  submitText,
  savingText = 'Guardando...',
  submitVariant = 'primary',
  cancelText = 'Cancelar',
  onCancel,
}) {
  return (
    <div className={styles.actions}>
      <Button variant="secondary" disabled={isSaving} onClick={onCancel}>
        {cancelText}
      </Button>
      <Button
        type="submit"
        variant={submitVariant}
        isLoading={isSaving}
        loadingText={savingText}
      >
        {submitText}
      </Button>
    </div>
  )
}

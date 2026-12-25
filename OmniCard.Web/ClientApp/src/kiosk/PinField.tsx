import { TextField } from '@mui/material';

/** A PIN being typed on a shared screen: dots, digits only, and not a password field, so the browser never offers to
 *  save it for the next customer. */
export function PinField({ label, value, onChange, helperText }: { label: string; value: string; onChange: (value: string) => void; helperText?: string }) {
  return (
    <TextField
      label={label}
      value={value}
      onChange={(e) => onChange(e.target.value.replace(/\D/g, ''))}
      helperText={helperText}
      autoComplete="off"
      inputProps={{ inputMode: 'numeric', maxLength: 6, style: { WebkitTextSecurity: 'disc', letterSpacing: 4 } as React.CSSProperties }}
    />
  );
}

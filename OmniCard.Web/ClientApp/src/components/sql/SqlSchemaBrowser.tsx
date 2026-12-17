import { Accordion, AccordionDetails, AccordionSummary, Alert, Chip, CircularProgress, Paper, Typography } from '@mui/material';
import ExpandMoreIcon from '@mui/icons-material/ExpandMore';
import type { DashboardSqlTableDto } from '../../api/types';

/** The tables (and their columns) a read-only query may read, A→Z. Clicking a table or column name hands it to
 * `onInsert` (the editor puts it at the caret). Shared by SQL widgets and Reports ▸ Custom SQL reports. */
export function SqlSchemaBrowser({
  tables,
  isLoading,
  error,
  onInsert,
  hint,
  maxHeight = 260,
}: {
  tables: DashboardSqlTableDto[] | undefined;
  isLoading: boolean;
  error: unknown;
  onInsert: (text: string) => void;
  hint: string;
  maxHeight?: number | string;
}) {
  return (
    <Paper variant="outlined" sx={{ maxHeight, overflow: 'auto', p: 1 }}>
      <Typography variant="caption" color="text.secondary">
        {hint}
      </Typography>
      {isLoading && <CircularProgress size={20} sx={{ display: 'block', m: 1 }} />}
      {!!error && <Alert severity="error">{(error as Error).message}</Alert>}
      {tables?.map((table) => (
        <Accordion key={table.name} disableGutters elevation={0} sx={{ '&:before': { display: 'none' } }}>
          <AccordionSummary expandIcon={<ExpandMoreIcon />} sx={{ minHeight: 32, '& .MuiAccordionSummary-content': { my: 0.5 } }}>
            <Typography
              variant="body2"
              component="span"
              sx={{ fontFamily: 'monospace', cursor: 'copy', '&:hover': { textDecoration: 'underline' } }}
              onClick={(e) => {
                e.stopPropagation();
                onInsert(table.name);
              }}
            >
              {table.name}
            </Typography>
          </AccordionSummary>
          <AccordionDetails sx={{ pt: 0, display: 'flex', flexWrap: 'wrap', gap: 0.5 }}>
            {table.columns.map((c) => (
              <Chip
                key={c.name}
                size="small"
                variant="outlined"
                label={`${c.name} · ${c.type}`}
                onClick={() => onInsert(c.name)}
                sx={{ fontFamily: 'monospace' }}
              />
            ))}
          </AccordionDetails>
        </Accordion>
      ))}
    </Paper>
  );
}

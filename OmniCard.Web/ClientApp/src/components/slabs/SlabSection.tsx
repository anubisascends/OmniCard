import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useMutation } from '@tanstack/react-query';
import { Alert, Box, Button, Stack, Tooltip, Typography } from '@mui/material';
import WorkspacePremiumIcon from '@mui/icons-material/WorkspacePremium';
import { api } from '../../api/client';
import type { CardDto } from '../../api/types';
import { SlabCertDetails } from './SlabCertDetails';
import { SlabChip } from './SlabChip';
import { VerifySlabDialog } from './VerifySlabDialog';

/** The grading part of the card editor: a slab's details with its actions, or "Mark as graded" on a raw copy. */
export function SlabSection({ card, readOnly, onChanged }: { card: CardDto; readOnly: boolean; onChanged: () => void }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const slab = card.slab;
  const remove = useMutation({ mutationFn: () => api.slabRemove(card.id), onSuccess: onChanged });

  return (
    <Box>
      {!slab ? (
        <Tooltip title={card.quantity > 1 ? t('slabs.section.stackTooltip') : ''}>
          <span>
            <Button
              variant="outlined"
              fullWidth
              startIcon={<WorkspacePremiumIcon />}
              onClick={() => setOpen(true)}
              disabled={readOnly || card.quantity > 1}
            >
              {t('slabs.section.mark')}
            </Button>
          </span>
        </Tooltip>
      ) : (
        <Stack spacing={1} data-testid="slab-section">
          <Typography variant="subtitle2">{t('slabs.section.title')}</Typography>
          {slab.cert ? (
            <SlabCertDetails cert={slab.cert} />
          ) : (
            <Stack direction="row" spacing={1} alignItems="center">
              <SlabChip slab={slab} />
              <Typography variant="body2" color="text.secondary">
                {slab.certNumber ? t('slabs.certShort', { cert: slab.certNumber }) : t('slabs.noCert')} · {t('slabs.notVerified')}
              </Typography>
            </Stack>
          )}
          <Stack direction="row" spacing={1}>
            <Button size="small" onClick={() => setOpen(true)} disabled={readOnly}>
              {t('slabs.section.edit')}
            </Button>
            <Button
              size="small"
              color="error"
              disabled={readOnly || remove.isPending}
              onClick={() => {
                if (confirm(t('slabs.section.removeConfirm', { name: card.name }))) remove.mutate();
              }}
            >
              {t('slabs.section.remove')}
            </Button>
          </Stack>
        </Stack>
      )}
      {remove.error && <Alert severity="error">{(remove.error as Error).message}</Alert>}
      <VerifySlabDialog
        open={open}
        target={{ lotId: card.id, name: card.name, slab }}
        onClose={() => setOpen(false)}
        onSaved={onChanged}
      />
    </Box>
  );
}

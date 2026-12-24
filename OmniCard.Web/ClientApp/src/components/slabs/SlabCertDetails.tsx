import type { ReactNode } from 'react';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Alert, Box, Button, Link, Stack, Typography } from '@mui/material';
import PhotoLibraryIcon from '@mui/icons-material/PhotoLibrary';
import { api } from '../../api/client';
import type { SlabCertDto } from '../../api/types';
import { useFormatters } from '../../i18n/format';
import { certUrl } from '../../lib/slabs';

/** A verified certificate as the grading company describes it, with a warning when its status isn't good. The slab's
 *  photos are asked for only when wanted: each look-up counts against the token's daily limit. */
export function SlabCertDetails({ cert }: { cert: SlabCertDto }) {
  const { t } = useTranslation();
  const fmt = useFormatters();
  const photos = useMutation({ mutationFn: () => api.slabImages(cert.company, cert.certNumber) });
  const urls = photos.data ?? cert.imageUrls ?? null;
  const link = certUrl(cert.company, cert.certNumber);

  const rows: [string, ReactNode][] = [
    [t('slabs.fields.subject'), cert.cardName],
    [t('slabs.fields.brand'), cert.setName],
    [t('slabs.fields.year'), cert.year],
    [t('slabs.fields.cardNumber'), cert.cardNumber],
    [t('slabs.fields.variety'), cert.variety],
    [t('slabs.fields.labelType'), cert.labelType],
    [t('slabs.fields.autograph'), cert.autographGrade],
    [t('slabs.fields.population'), cert.totalPopulation == null ? null : fmt.number(cert.totalPopulation)],
    [t('slabs.fields.populationHigher'), cert.populationHigher == null ? null : fmt.number(cert.populationHigher)],
    [t('slabs.fields.status'), cert.itemStatus],
  ];

  return (
    <Box data-testid="slab-cert">
      <Stack direction="row" spacing={1} alignItems="baseline" flexWrap="wrap" useFlexGap>
        <Typography variant="h6" component="span">
          {t(`slabs.companies.${cert.company}`)} {cert.grade}
        </Typography>
        {cert.gradeDescription && <Typography color="text.secondary">{cert.gradeDescription}</Typography>}
        <Typography variant="body2" color="text.secondary">
          {link ? (
            <Link href={link} target="_blank" rel="noopener noreferrer">
              {t('slabs.certShort', { cert: cert.certNumber })}
            </Link>
          ) : (
            t('slabs.certShort', { cert: cert.certNumber })
          )}
        </Typography>
      </Stack>
      {cert.statusWarning && (
        <Alert severity="warning" sx={{ my: 1 }}>
          {t('slabs.statusWarning', { status: cert.itemStatus })}
        </Alert>
      )}
      <Box component="dl" sx={{ display: 'grid', gridTemplateColumns: 'auto 1fr', columnGap: 2, rowGap: 0.25, my: 1 }}>
        {rows
          .filter(([, value]) => value != null && value !== '')
          .map(([label, value]) => (
            <Box key={label} sx={{ display: 'contents' }}>
              <Typography component="dt" variant="body2" color="text.secondary">
                {label}
              </Typography>
              <Typography component="dd" variant="body2" sx={{ m: 0, overflowWrap: 'anywhere' }}>
                {value}
              </Typography>
            </Box>
          ))}
      </Box>
      <Typography variant="caption" color="text.secondary" component="div">
        {t('slabs.checkedAt', { when: fmt.dateTime(cert.verifiedAt) })}
      </Typography>
      {urls == null ? (
        <Button size="small" startIcon={<PhotoLibraryIcon />} onClick={() => photos.mutate()} disabled={photos.isPending} sx={{ mt: 0.5 }}>
          {photos.isPending ? t('slabs.loadingPhotos') : t('slabs.showPhotos')}
        </Button>
      ) : urls.length === 0 ? (
        <Typography variant="body2" color="text.secondary">
          {t('slabs.noPhotos')}
        </Typography>
      ) : (
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ mt: 1 }}>
          {urls.map((url, i) => (
            <Link key={url} href={url} target="_blank" rel="noopener noreferrer">
              <Box
                component="img"
                src={url}
                alt={t('slabs.photoAlt', { number: i + 1 })}
                referrerPolicy="no-referrer"
                sx={{ height: 180, borderRadius: 1, display: 'block' }}
              />
            </Link>
          ))}
        </Stack>
      )}
      {photos.error && <Alert severity="error" sx={{ mt: 1 }}>{(photos.error as Error).message}</Alert>}
    </Box>
  );
}

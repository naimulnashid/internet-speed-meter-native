import type { ImageMetadata } from 'astro';

/**
 * The README's screenshots, imported from docs/screenshots so the site and the
 * README always show the same images: invented demo data, each page dark and
 * `-light`.
 */
const files = import.meta.glob<ImageMetadata>('../../../docs/screenshots/*.webp', {
  eager: true,
  import: 'default',
});

export interface Screenshot {
  dark: ImageMetadata;
  light: ImageMetadata;
}

/** One image by its file name. */
export function screenshotFile(file: string): ImageMetadata {
  const hit = Object.entries(files).find(([path]) => path.endsWith(`/${file}.webp`));
  if (!hit) throw new Error(`docs/screenshots/${file}.webp is missing`);
  return hit[1];
}

/** A screenshot in both themes, by its base name ("overview"). */
export function screenshot(name: string): Screenshot {
  return { dark: screenshotFile(name), light: screenshotFile(`${name}-light`) };
}

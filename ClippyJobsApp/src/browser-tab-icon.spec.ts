import brandTemplate from './app/shared/brand/brand.component.html' with { loader: 'text' };
import indexHtml from './index.html' with { loader: 'text' };
import touchIcon from '../public/apple-touch-icon.png' with { loader: 'binary' };
import favicon from '../public/favicon.ico' with { loader: 'binary' };
import faviconSvg from '../public/favicon.svg' with { loader: 'text' };

// The build copies public/ unchanged to the app root (angular.json "assets"), so these are the served files.

function pathOf(svg: string): string | null {
  return /\sd="([^"]+)"/.exec(svg)?.[1] ?? null;
}

function littleEndian16(bytes: Uint8Array, offset: number): number {
  return bytes[offset] | (bytes[offset + 1] << 8);
}

function littleEndian32(bytes: Uint8Array, offset: number): number {
  return new DataView(bytes.buffer, bytes.byteOffset).getUint32(offset, true);
}

function bigEndian32(bytes: Uint8Array, offset: number): number {
  return new DataView(bytes.buffer, bytes.byteOffset).getUint32(offset);
}

const pngSignature = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

describe('browser tab icon', () => {
  it('links the SVG icon, the ICO fallback and the home-screen icon from index.html', () => {
    const head = new DOMParser().parseFromString(indexHtml, 'text/html').head;
    const links = Array.from(
      head.querySelectorAll('link[rel="icon"], link[rel="apple-touch-icon"]'),
    ).map((link) => ({
      rel: link.getAttribute('rel'),
      href: link.getAttribute('href'),
      type: link.getAttribute('type'),
      sizes: link.getAttribute('sizes'),
    }));

    expect(links).toEqual([
      { rel: 'icon', href: 'favicon.svg', type: 'image/svg+xml', sizes: null },
      { rel: 'icon', href: 'favicon.ico', type: null, sizes: '32x32' },
      { rel: 'apple-touch-icon', href: 'apple-touch-icon.png', type: null, sizes: null },
    ]);
    expect(head.querySelector('title')?.textContent).toBe('ClippyJobs');
  });

  it('draws the same paperclip as the brand component', () => {
    expect(pathOf(faviconSvg)).not.toBeNull();
    expect(pathOf(faviconSvg)).toBe(pathOf(brandTemplate));
  });

  it('ships a favicon.ico with 16, 32 and 48 px images', () => {
    const count = littleEndian16(favicon, 4);
    const sizes = Array.from({ length: count }, (_, i) => favicon[6 + i * 16] || 256).sort(
      (a, b) => a - b,
    );

    expect(littleEndian16(favicon, 2)).toBe(1);
    expect(sizes).toEqual([16, 32, 48]);
  });

  it('stores PNG frames in favicon.ico, unlike the BMP frames of the Angular template icon', () => {
    const count = littleEndian16(favicon, 4);
    const frameStarts = Array.from({ length: count }, (_, i) => {
      const offset = littleEndian32(favicon, 6 + i * 16 + 12);
      return Array.from(favicon.subarray(offset, offset + pngSignature.length));
    });

    expect(count).toBeGreaterThan(0);
    expect(frameStarts).toEqual(Array.from({ length: count }, () => pngSignature));
  });

  it('ships a 180 px apple-touch-icon.png', () => {
    expect(Array.from(touchIcon.subarray(1, 4), (byte) => String.fromCharCode(byte)).join('')).toBe(
      'PNG',
    );
    expect(bigEndian32(touchIcon, 16)).toBe(180);
    expect(bigEndian32(touchIcon, 20)).toBe(180);
  });
});

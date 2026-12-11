import { makeQrMatrix } from './authenticator-qr-vendor.mjs'

// Provisioning URIs are percent-encoded by the server. Keep the secret in this document.
export function authenticatorQr(uri: string): { path: string; size: number } | null {
  if (!uri.startsWith('otpauth://totp/') || !/^[!-~]+$/.test(uri) || uri.length > 440) return null
  try {
    const modules = makeQrMatrix(uri)
    const size = modules.length
    let path = ''
    for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) if (modules[y][x]) path += 'M' + (x + 4) + ' ' + (y + 4) + 'h1v1h-1z'
    return { path, size: size + 8 }
  } catch { return null }
}

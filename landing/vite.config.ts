// GitHub Pages は /unified-device-simulator/ 直下で配信されるため、
// アセット URL はすべて相対 ('./') にする（ドキュメントサイト /api/ へのリンクも相対で揃える）。
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  base: './',
  plugins: [react()],
  // 正典アイコン (assets/brand) をそのまま dist 直下にコピーする。
  // ラスタ同様に第二コピーを作らず、generate-icons の正典を唯一の情報源にする。
  publicDir: '../assets/brand',
  build: {
    outDir: 'dist',
    emptyOutDir: true,
  },
  server: {
    fs: { allow: ['..'] },
  },
});

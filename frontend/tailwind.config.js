/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{js,ts,jsx,tsx}'],
  theme: {
    extend: {
      colors: {
        brand: {
          50: '#eef6ff',
          100: '#d9ebff',
          500: '#1d6feb',
          600: '#1557c0',
          700: '#114499',
          900: '#0b254f'
        }
      }
    }
  },
  plugins: []
};

// Importación de ficheros como texto con el sufijo «?raw» de Vite (p. ej. la interfaz clásica en las pruebas).
declare module "*?raw" {
  const contenido: string;
  export default contenido;
}

// import.meta.glob de Vite (p. ej. la política de textos de campo recorre todas las pantallas).
interface ImportMeta {
  glob(patron: string | string[], opciones: { query: string; import: string; eager: true }): Record<string, unknown>;
}

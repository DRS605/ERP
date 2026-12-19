// Importación de ficheros como texto con el sufijo «?raw» de Vite (p. ej. la interfaz clásica en las pruebas).
declare module "*?raw" {
  const contenido: string;
  export default contenido;
}

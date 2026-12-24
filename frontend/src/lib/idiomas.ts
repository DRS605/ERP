// Los idiomas en los que pueden salir los documentos de venta (los mismos que Idiomas del servidor).

export interface Idioma { codigo: string; nombre: string }

/** El de los documentos de quien no tiene otro. */
export const ESPANOL = "es";

export const IDIOMAS: Idioma[] = [
  { codigo: ESPANOL, nombre: "Español" },
  { codigo: "en", nombre: "Inglés" },
  { codigo: "fr", nombre: "Francés" },
  { codigo: "de", nombre: "Alemán" },
  { codigo: "it", nombre: "Italiano" },
  { codigo: "pt", nombre: "Portugués" },
];
/** A los que se traducen los nombres. */
export const OTROS_IDIOMAS = IDIOMAS.filter((i) => i.codigo !== ESPANOL);

/** «Inglés». Vacío si es español. */
export const nombreDeIdioma = (codigo: string | null | undefined) => OTROS_IDIOMAS.find((i) => i.codigo === codigo)?.nombre ?? "";

/** Para pedir el PDF en español de un documento que el cliente recibe en otro idioma. */
export const EN_ESPANOL = `?idioma=${ESPANOL}`;

/** Un nombre en otros idiomas, por el código de cada uno. */
export type EnIdiomas = Record<string, string>;

/** Para guardar: sin los que se han dejado vacíos. */
export const traducidos = (nombres: EnIdiomas): EnIdiomas => Object.fromEntries(Object.entries(nombres).map(([k, v]) => [k, v.trim()]).filter(([, v]) => v));

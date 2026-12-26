// Los diseños de los impresos: su forma, tal como la guarda la API, y los cambios que se les hacen al diseñarlos. Todo cambio devuelve un diseño nuevo: así deshacer es
// volver al anterior.
import { useCallback, useEffect, useState } from "react";
import { api } from "./cliente";
import { identificador } from "./identificador";

export const IMPRESOS = [
  { tipo: "Presupuesto", nombre: "Presupuestos", singular: "Presupuesto", series: ["Presupuesto"] },
  { tipo: "PedidoVenta", nombre: "Pedidos de venta", singular: "Pedido de venta", series: ["PedidoVenta"] },
  { tipo: "AlbaranVenta", nombre: "Albaranes de venta", singular: "Albarán de venta", series: ["AlbaranVenta"] },
  { tipo: "Factura", nombre: "Facturas", singular: "Factura", series: ["Factura", "Rectificativa", "Ticket"] },
  { tipo: "DevolucionVenta", nombre: "Devoluciones de clientes", singular: "Devolución de cliente", series: ["DevolucionVenta"] },
  { tipo: "PeticionOferta", nombre: "Peticiones de oferta", singular: "Petición de oferta", series: ["PeticionOferta"], deCompra: true },
  { tipo: "PedidoCompra", nombre: "Pedidos de compra", singular: "Pedido de compra", series: ["PedidoCompra"], deCompra: true },
  { tipo: "AlbaranCompra", nombre: "Albaranes de compra", singular: "Albarán de compra", series: ["AlbaranCompra"], deCompra: true },
  { tipo: "DevolucionCompra", nombre: "Devoluciones a proveedores", singular: "Devolución a proveedor", series: ["DevolucionCompra"], deCompra: true },
] as const;
export type TipoImpreso = (typeof IMPRESOS)[number]["tipo"];
export const impreso = (tipo: TipoImpreso) => IMPRESOS.find((i) => i.tipo === tipo) ?? IMPRESOS[3];
/** De quién es el documento: por él se le puede asignar un diseño propio. */
export const terceroDe = (tipo: TipoImpreso): "Cliente" | "Proveedor" => ("deCompra" in impreso(tipo) ? "Proveedor" : "Cliente");

/** En un desplegable, el diseño con el que se imprime si no hay otro. Así lo llama también la API. */
export const ESTANDAR = "estandar";

export type TipoElemento = "Texto" | "Datos" | "Imagen" | "Codigo" | "Raya" | "Espacio" | "SaltoPagina" | "Emisor" | "Titulo" | "Cliente" | "Tabla" | "Impuestos" | "Totales" | "Contravalor"
  | "Vencimientos" | "CuentaCobro" | "Firma" | "QrTributario" | "Avisos" | "Menciones";
export type Alineacion = "Izquierda" | "Centro" | "Derecha" | "Justificado";
export type FormatoValor = "Texto" | "Numero" | "Importe" | "Precio" | "Cantidad" | "Porcentaje" | "Entero" | "Fecha" | "Logico" | "Decimales";

export interface EstiloDiseno {
  letra?: number | null;
  negrita?: boolean;
  cursiva?: boolean;
  /** «tinta», «gris», «marca», «rojo» o «#1A2B3C». */
  color?: string | null;
  alineacion?: Alineacion;
  fondo?: string | null;
  borde?: number;
  colorBorde?: string | null;
  relleno?: number;
}
export interface DatoDiseno { rotulo: string; valor: string; condicion?: string | null }
export interface ColumnaTabla {
  titulo: string;
  valor: string;
  detalle?: string | null;
  ancho?: number | null;
  alineacion?: Alineacion;
  formato?: FormatoValor | null;
  condicion?: string | null;
  negrita?: boolean;
  suma?: boolean;
}
export interface Elemento {
  id: string;
  tipo: TipoElemento;
  condicion?: string | null;
  estilo?: EstiloDiseno;
  texto?: string | null;
  rotulo?: string | null;
  alto?: number | null;
  ancho?: number | null;
  imagenId?: string | null;
  codigo?: "Qr" | "Code128" | "Ean13";
  grosor?: number;
  disposicion?: "Recuadro" | "Renglones" | "Sumas";
  porFila?: number;
  datos?: DatoDiseno[];
  conLogo?: boolean;
  conContacto?: boolean;
  conEntrega?: boolean;
  origen?: string;
  columnas?: ColumnaTabla[];
  grupo?: string | null;
  reunirGrupos?: boolean;
  subtotales?: boolean;
  filtro?: string | null;
  conTitulos?: boolean;
  rayado?: "Rayas" | "Alterno" | "Rejilla" | "Ninguno";
}
export interface ColumnaBanda { ancho?: number; anchoFijo?: number | null; seQuitaVacia?: boolean; abajo?: boolean; elementos: Elemento[] }
export interface Banda { columnas: ColumnaBanda[]; condicion?: string | null; enPaginas?: "Todas" | "Primera" | "Siguientes"; junta?: boolean; hueco?: number; antes?: number }
export interface Hoja {
  tamano?: "A4" | "A5" | "Carta";
  apaisada?: boolean;
  margenArriba?: number;
  margenAbajo?: number;
  margenIzquierda?: number;
  margenDerecha?: number;
  letra?: number;
  color?: string | null;
  separacion?: number;
  marcaDeAgua?: string | null;
}
export interface Diseno { hoja: Hoja; cabecera: Banda[]; cuerpo: Banda[]; pie: Banda[]; traducciones: Record<string, Record<string, string>> }

// ---------------------------------------------------------------------------- Lo que devuelve la API

export interface AsignacionDiseno {
  id: string;
  tipo: TipoImpreso;
  ambito: "Empresa" | "Serie" | "Cliente" | "Proveedor";
  serieId: string | null;
  serie: string | null;
  clienteId: string | null;
  cliente: string | null;
  proveedorId: string | null;
  proveedor: string | null;
  /** Null = el estándar. */
  disenoId: string | null;
  diseno: string | null;
}
export interface DisenoResumen {
  id: string;
  tipo: TipoImpreso;
  nombre: string;
  correcto: boolean;
  version: number;
  cambiadoPor: string | null;
  actualizadoEn: string;
  asignaciones: AsignacionDiseno[];
}
export interface Reparo { elementoId: string | null; mensaje: string; impide: boolean; sinDibujo: boolean }
export interface VersionDiseno { numero: number; nota: string | null; guardadoPor: string | null; guardadoEn: string }
export interface FichaDiseno { datos: DisenoResumen; contenido: Diseno; reparos: Reparo[]; versiones: VersionDiseno[] }
export interface ImagenImpreso { id: string; nombre: string; tipo: string; tamano: number; ancho: number; alto: number; creadoEn: string }
export interface CampoImpreso { campo: { clave: string; nombre: string; formato: FormatoValor; fila: string | null }; grupo: string }
export interface FuncionFormula { nombre: string; grupo: string; sintaxis: string; descripcion: string; ejemplo: string }
export interface DefinicionImpreso { tipo: TipoImpreso; elementos: TipoElemento[]; campos: CampoImpreso[]; tablas: string[]; funciones: FuncionFormula[]; estandar: Diseno; /** Los que ya traduce el programa: del texto en español, el de cada idioma. */ textos: Record<string, Record<string, string>> }
export interface Zona { elementoId: string; x: number; y: number; ancho: number; alto: number }
export interface PaginaPrevia { svg: string; ancho: number; alto: number; zonas: Zona[] }
export interface VistaDiseno { paginas: PaginaPrevia[]; reparos: Reparo[]; esEjemplo: boolean }

/** Los diseños de la empresa, para elegir uno. Quien no puede verlos se queda sin ninguno. */
export function useDisenos(): { disenos: DisenoResumen[] | null; releer: () => Promise<void> } {
  const [disenos, setDisenos] = useState<DisenoResumen[] | null>(null);
  const releer = useCallback(() => api.get<DisenoResumen[]>("/disenos-impresos").then((l) => setDisenos(Array.isArray(l) ? l : [])).catch(() => setDisenos([])), []);
  useEffect(() => void releer(), [releer]);
  return { disenos, releer };
}

// ---------------------------------------------------------------------------- Cómo se llama cada cosa

export const ELEMENTOS: Record<TipoElemento, { nombre: string; grupo: "Contenido" | "Documento" | "Composición" }> = {
  Texto: { nombre: "Texto", grupo: "Contenido" },
  Datos: { nombre: "Bloque de datos", grupo: "Contenido" },
  Tabla: { nombre: "Tabla", grupo: "Contenido" },
  Imagen: { nombre: "Imagen", grupo: "Contenido" },
  Codigo: { nombre: "Código QR o de barras", grupo: "Contenido" },
  Firma: { nombre: "Firma", grupo: "Contenido" },
  Emisor: { nombre: "Datos de la empresa", grupo: "Documento" },
  Titulo: { nombre: "Título, número y fecha", grupo: "Documento" },
  Cliente: { nombre: "Cliente y entrega", grupo: "Documento" },
  Impuestos: { nombre: "Cuadro de impuestos", grupo: "Documento" },
  Totales: { nombre: "Totales", grupo: "Documento" },
  Contravalor: { nombre: "Contravalor en euros", grupo: "Documento" },
  Vencimientos: { nombre: "Vencimientos", grupo: "Documento" },
  CuentaCobro: { nombre: "Cuenta de cobro", grupo: "Documento" },
  QrTributario: { nombre: "QR tributario", grupo: "Documento" },
  Avisos: { nombre: "Rectificación y anulación", grupo: "Documento" },
  Menciones: { nombre: "Menciones legales", grupo: "Documento" },
  Raya: { nombre: "Línea horizontal", grupo: "Composición" },
  Espacio: { nombre: "Espacio en blanco", grupo: "Composición" },
  SaltoPagina: { nombre: "Salto de página", grupo: "Composición" },
};
/** Cómo se llama en un documento. */
export const nombreDeTipo = (tipo: TipoElemento, documento: TipoImpreso) => (tipo === "Cliente" && terceroDe(documento) === "Proveedor" ? "Proveedor y entrega" : ELEMENTOS[tipo].nombre);
export const PARTES = [
  { parte: "cabecera", nombre: "Cabecera" },
  { parte: "cuerpo", nombre: "Cuerpo" },
  { parte: "pie", nombre: "Pie" },
] as const;
export type Parte = (typeof PARTES)[number]["parte"];

/** Un texto con sus campos por el nombre del catálogo, y una fórmula por los campos que usa. */
export const textoLegible = (texto: string, { campos }: Pick<DefinicionImpreso, "campos">) => texto.replace(/\{([^}]*)\}/g, (entera, formula: string) => {
  const claves = formula.replace(/"[^"]*"/g, "").match(/[\p{L}_][\p{L}\p{N}_.]*/gu) ?? [];
  return [...new Set(claves.flatMap((k) => campos.find((c) => c.campo.clave === k)?.campo.nombre ?? []))].join(", ") || entera;
});

const recorte = (texto: string, largo = 40) => (texto.length > largo ? `${texto.slice(0, largo - 1)}…` : texto);
/** «Texto: Gracias por su confianza»: para reconocerlo en la estructura. */
export function nombreDeElemento(e: Elemento, definicion: Pick<DefinicionImpreso, "tipo" | "campos">): string {
  const nombre = nombreDeTipo(e.tipo, definicion.tipo);
  const suyo = e.tipo === "Texto" || e.tipo === "Codigo" || e.tipo === "Firma" ? e.texto
    : e.tipo === "Datos" ? (e.datos ?? []).map((d) => d.rotulo).filter(Boolean).join(", ")
    : e.tipo === "Tabla" ? NOMBRES_TABLA[e.origen ?? "Linea"] : null;
  return suyo?.trim() ? `${nombre}: ${recorte(textoLegible(suyo, definicion).trim().replace(/\s+/g, " "))}` : nombre;
}
export const NOMBRES_TABLA: Record<string, string> = { Linea: "Líneas", Vencimiento: "Vencimientos", Impuesto: "Impuestos" };

// ---------------------------------------------------------------------------- Dónde está cada elemento

/** El sitio de un elemento: en qué parte, en qué banda, en qué columna y el qué hace. */
export interface Sitio { parte: Parte; banda: number; columna: number; indice: number }

export function sitioDe(diseno: Diseno, id: string): Sitio | null {
  for (const { parte } of PARTES) {
    for (let banda = 0; banda < diseno[parte].length; banda++) {
      for (let columna = 0; columna < diseno[parte][banda].columnas.length; columna++) {
        const indice = diseno[parte][banda].columnas[columna].elementos.findIndex((e) => e.id === id);
        if (indice >= 0) return { parte, banda, columna, indice };
      }
    }
  }
  return null;
}
export const elementosDe = (diseno: Diseno): Elemento[] => PARTES.flatMap(({ parte }) => diseno[parte]).flatMap((b) => b.columnas).flatMap((c) => c.elementos);
export function elementoDe(diseno: Diseno, id: string | null): Elemento | null {
  return id === null ? null : elementosDe(diseno).find((e) => e.id === id) ?? null;
}

export const nuevoId = () => identificador().replaceAll("-", "").slice(0, 8);

const DEL_CATALOGO: Partial<Record<TipoElemento, Partial<Elemento>>> = {
  Texto: { texto: "Texto" },
  Datos: { disposicion: "Recuadro", porFila: 4, datos: [{ rotulo: "Su referencia", valor: "{Referencia}" }, { rotulo: "Forma de pago", valor: "{FormaPago}" }, { rotulo: "Almacén", valor: "{Almacen}" }] },
  Imagen: { alto: 20 },
  Codigo: { codigo: "Qr", texto: "{Numero}", alto: 22 },
  Raya: { grosor: 0.75 },
  Espacio: { alto: 5 },
  Firma: { texto: "Firma", alto: 18 },
  Tabla: {
    origen: "Linea",
    columnas: [
      { titulo: "Descripción", valor: "{Linea.Descripcion}" },
      { titulo: "Cantidad", valor: "{Linea.Cantidad}", ancho: 70, alineacion: "Derecha" },
      { titulo: "Precio", valor: "{Linea.Precio}", ancho: 70, alineacion: "Derecha" },
      { titulo: "Importe", valor: "{Linea.Base}", ancho: 80, alineacion: "Derecha" },
    ],
  },
};
/** Uno recién sacado del catálogo, con lo que hace falta para que ya se vea. Se queda sin los datos que ese documento no tenga. */
export function elementoNuevo(tipo: TipoElemento, definicion: Pick<DefinicionImpreso, "campos">): Elemento {
  const e = structuredClone(DEL_CATALOGO[tipo] ?? {});
  const existe = ({ valor }: { valor: string }) => definicion.campos.some((c) => `{${c.campo.clave}}` === valor);
  return { ...e, ...(e.datos && { datos: e.datos.filter(existe) }), ...(e.columnas && { columnas: e.columnas.filter(existe) }), id: nuevoId(), tipo };
}

// ---------------------------------------------------------------------------- Cambios

const conLista = <T,>(lista: T[], i: number, cambio: (x: T) => T) => lista.map((x, k) => (k === i ? cambio(x) : x));

export const cambiarBanda = (d: Diseno, parte: Parte, banda: number, cambio: Partial<Banda>): Diseno => ({ ...d, [parte]: conLista(d[parte], banda, (b) => ({ ...b, ...cambio })) });

export const cambiarColumna = (d: Diseno, parte: Parte, banda: number, columna: number, cambio: Partial<ColumnaBanda>): Diseno =>
  cambiarBanda(d, parte, banda, { columnas: conLista(d[parte][banda].columnas, columna, (c) => ({ ...c, ...cambio })) });

const conElementos = (d: Diseno, s: Omit<Sitio, "indice">, cambio: (e: Elemento[]) => Elemento[]): Diseno =>
  cambiarColumna(d, s.parte, s.banda, s.columna, { elementos: cambio(d[s.parte][s.banda].columnas[s.columna].elementos) });

export function cambiarElemento(d: Diseno, id: string, cambio: Partial<Elemento>): Diseno {
  const s = sitioDe(d, id);
  return s ? conElementos(d, s, (l) => conLista(l, s.indice, (e) => ({ ...e, ...cambio, id: e.id, tipo: e.tipo }))) : d;
}

/** Una columna o una banda que se quedan sin nada desaparecen, salvo que la columna guarde el hueco de otra. */
function sinVacias(d: Diseno, s: Omit<Sitio, "indice">): Diseno {
  const banda = d[s.parte][s.banda];
  if (banda.columnas[s.columna].elementos.length > 0) return d;
  const columnas = banda.columnas.filter((_, i) => i !== s.columna);
  return columnas.some((c) => c.elementos.length > 0) ? cambiarBanda(d, s.parte, s.banda, { columnas }) : { ...d, [s.parte]: d[s.parte].filter((_, i) => i !== s.banda) };
}

export function quitarElemento(d: Diseno, id: string): Diseno {
  const s = sitioDe(d, id);
  return s ? sinVacias(conElementos(d, s, (l) => l.filter((e) => e.id !== id)), s) : d;
}

/** Dónde se deja un elemento: junto a otro, en una banda nueva, o en una columna vacía. */
export type Destino =
  | { junto: string; lado: "encima" | "debajo" | "izquierda" | "derecha" }
  | { parte: Parte; banda: number }
  | { parte: Parte; banda: number; columna: number };

function poner(d: Diseno, e: Elemento, destino: Destino): Diseno {
  if ("junto" in destino) {
    const s = sitioDe(d, destino.junto);
    if (!s) return d;
    if (destino.lado === "encima" || destino.lado === "debajo") {
      const i = s.indice + (destino.lado === "debajo" ? 1 : 0);
      return conElementos(d, s, (l) => [...l.slice(0, i), e, ...l.slice(i)]);
    }
    const i = s.columna + (destino.lado === "derecha" ? 1 : 0);
    const { columnas } = d[s.parte][s.banda];
    return cambiarBanda(d, s.parte, s.banda, { columnas: [...columnas.slice(0, i), { ancho: 1, elementos: [e] }, ...columnas.slice(i)] });
  }
  if ("columna" in destino) return conElementos(d, destino, (l) => [...l, e]);
  const bandas = d[destino.parte];
  return { ...d, [destino.parte]: [...bandas.slice(0, destino.banda), { columnas: [{ elementos: [e] }] }, ...bandas.slice(destino.banda)] };
}

export const insertarElemento = (d: Diseno, e: Elemento, destino: Destino): Diseno => poner(d, e, destino);

/** Lleva un elemento a otro sitio. Se pone primero y se quita después, para que quitarlo no descoloque el destino. */
export function moverElemento(d: Diseno, id: string, destino: Destino): Diseno {
  const e = elementoDe(d, id);
  if (!e || ("junto" in destino && destino.junto === id)) return d;
  const PROVISIONAL = "·moviendo·";
  const puesto = poner(d, { ...e, id: PROVISIONAL }, destino);
  if (puesto === d) return d;
  const quitado = quitarElemento(puesto, id);
  const s = sitioDe(quitado, PROVISIONAL)!;
  return conElementos(quitado, s, (l) => conLista(l, s.indice, (x) => ({ ...x, id })));
}

/** Sube o baja un puesto: dentro de su columna y, al llegar al borde, a una banda propia por encima o por debajo. */
export function desplazarElemento(d: Diseno, id: string, hacia: -1 | 1): Diseno {
  const s = sitioDe(d, id);
  if (!s) return d;
  const { elementos } = d[s.parte][s.banda].columnas[s.columna];
  const vecino = elementos[s.indice + hacia];
  if (vecino) return moverElemento(d, id, { junto: vecino.id, lado: hacia < 0 ? "encima" : "debajo" });
  if (elementos.length === 1 && d[s.parte][s.banda].columnas.length === 1) return desplazarBanda(d, s.parte, s.banda, hacia);
  return moverElemento(d, id, { parte: s.parte, banda: s.banda + (hacia < 0 ? 0 : 1) });
}

export function duplicarElemento(d: Diseno, id: string): { diseno: Diseno; id: string } {
  const e = elementoDe(d, id);
  if (!e) return { diseno: d, id };
  const copia = { ...structuredClone(e), id: nuevoId() };
  return { diseno: poner(d, copia, { junto: id, lado: "debajo" }), id: copia.id };
}

export function desplazarBanda(d: Diseno, parte: Parte, banda: number, hacia: -1 | 1): Diseno {
  const bandas = [...d[parte]];
  const otra = banda + hacia;
  if (otra < 0 || otra >= bandas.length) return d;
  [bandas[banda], bandas[otra]] = [bandas[otra], bandas[banda]];
  return { ...d, [parte]: bandas };
}
export const quitarBanda = (d: Diseno, parte: Parte, banda: number): Diseno => ({ ...d, [parte]: d[parte].filter((_, i) => i !== banda) });

export const MAXIMO_COLUMNAS = 6;
export function anadirColumna(d: Diseno, parte: Parte, banda: number): Diseno {
  const { columnas } = d[parte][banda];
  return columnas.length >= MAXIMO_COLUMNAS ? d : cambiarBanda(d, parte, banda, { columnas: [...columnas, { ancho: 1, elementos: [] }] });
}
export function quitarColumna(d: Diseno, parte: Parte, banda: number, columna: number): Diseno {
  const columnas = d[parte][banda].columnas.filter((_, i) => i !== columna);
  return columnas.length === 0 ? quitarBanda(d, parte, banda) : cambiarBanda(d, parte, banda, { columnas });
}

// ---------------------------------------------------------------------------- Lo que se puede traducir

/** Con letra fuera de los campos, o dentro de una fórmula entre comillas. */
const conLetra = (renglon: string) => /\p{L}/u.test(renglon.replace(/\{[^{}]*\}/g, "")) || (renglon.match(/"[^"]*"/g) ?? []).some((x) => /\p{L}/u.test(x));

/** Los textos propios del diseño, renglón a renglón como los traduce el servidor. Los que solo son campos no se traducen. */
export function textosPropios(d: Diseno): string[] {
  const textos = elementosDe(d).flatMap((e) => [
    e.texto && e.tipo !== "Codigo" ? e.texto : null, e.rotulo ?? null, ...(e.tipo === "Datos" ? (e.datos ?? []).flatMap((x) => [x.rotulo, x.valor]) : []),
    ...(e.tipo === "Tabla" ? [e.grupo ?? null, ...(e.columnas ?? []).flatMap((c) => [c.titulo, c.valor, c.detalle ?? null])] : []),
  ]);
  return [...new Set([d.hoja.marcaDeAgua ?? null, ...textos].flatMap((t) => t?.split("\n") ?? []).map((r) => r.trim()).filter(conLetra))];
}

/** Con una traducción más, o una menos si se deja vacía. */
export function traducir(d: Diseno, texto: string, idioma: string, traducido: string): Diseno {
  const { [idioma]: _antes, ...otros } = d.traducciones[texto] ?? {};
  const suyas = traducido.trim() ? { ...otros, [idioma]: traducido } : otros;
  const { [texto]: _suyas, ...resto } = d.traducciones;
  return { ...d, traducciones: Object.keys(suyas).length > 0 ? { ...resto, [texto]: suyas } : resto };
}

import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";
import { useConsulta, useIr } from "../lib/ruta";
import { Modal } from "../components/Modal";
import { esIgic, useImpuestos } from "../lib/impuestos";
import { hoyIso, anioActual } from "../lib/hoy";
import { ReportGrid, exportarCsv, columnasPdf, filasTexto, type ColumnaInforme } from "../components/ReportGrid";

type Row = Record<string, unknown>;
type Filtro = "rango" | "dia" | "ninguno" | "extracto" | "trimestre" | "anio-solo" | "libroiva" | "sii";
interface Resp extends Record<string, unknown> { desde?: string; hasta?: string; }

/** <c>aeat</c>: código del modelo de una declaración informativa; su fichero pide antes los datos de presentación. */
interface Fichero { ruta: (f: Filtros) => string; nombre: (f: Filtros) => string; etiqueta: string; aeat?: string; }
interface DefInforme {
  clave: string; etiqueta: string; categoria: string; ruta: string; filtro: Filtro;
  columnas: ColumnaInforme[]; extraer: (dto: Resp) => Row[]; totales?: boolean;
  /** Columnas que dependen de lo cargado (p. ej. el libro de recibidas lleva más que el de expedidas). */
  columnasPara?: (dto: Resp) => ColumnaInforme[];
  fichero?: Fichero; soloFichero?: boolean; ayuda?: string;
  /** Avisos que hay que leer antes de presentar (documentos excluidos, datos que faltan…). */
  avisos?: (dto: Resp) => string[];
  /** Parámetros fijos de la consulta y del fichero. */
  parametros?: Record<string, string>;
  /** Solo para empresas que tienen tipos del IGIC canario. */
  igic?: boolean;
}

const col = (clave: string, titulo: string, tipo?: ColumnaInforme["tipo"]): ColumnaInforme => ({ clave, titulo, tipo });
/** Lo que se factura en un periodo va por la fecha en que se entregó, que consta si no es la de la factura. */
const libroExpedidas = (cuota: string): ColumnaInforme[] => [col("fecha", "Fecha", "fecha"), col("fechaOperacion", "Operación", "fecha"), col("documento", "Documento"),
  col("tipoDocumento", "Tipo"), col("rectifica", "Rectifica a"), col("tercero", "Tercero"), col("nif", "NIF"), col("base", "Base", "moneda"), col("cuota", cuota, "moneda")];
const lista = (dto: Resp, campo: string): Row[] => (Array.isArray(dto[campo]) ? (dto[campo] as Row[]) : []);
const modelo347 = (d: Resp): Resp => ((d.modelo347 ?? {}) as Resp);
const plural = (n: number, uno: string, varios: string) => `${n} ${n === 1 ? uno : varios}`;

function avisos347(d: Resp): string[] {
  const m = modelo347(d);
  const avisos: string[] = [];
  const conRetencion = Number(m.documentosConRetencion ?? 0);
  const extranjero = Number(m.documentosExtranjero ?? 0);
  if (conRetencion > 0) avisos.push(plural(conRetencion, "documento con retención de IRPF excluido: se declara en el 190 o el 180.", "documentos con retención de IRPF excluidos: se declaran en el 190 o el 180."));
  if (extranjero > 0) avisos.push(plural(extranjero, "documento con un tercero de fuera de España excluido: corresponde al 349, a exportación o a importación.", "documentos con terceros de fuera de España excluidos: corresponden al 349, a exportación o a importación."));
  const excluidosFicha = Number(m.documentosExcluidosFicha ?? 0);
  if (excluidosFicha > 0) avisos.push(plural(excluidosFicha, "documento de un tercero marcado «Excluir del modelo 347».", "documentos de terceros marcados «Excluir del modelo 347»."));
  const sinProvincia = [...lista(m, "clientes"), ...lista(m, "proveedores")].filter((l) => l.codigoProvincia === "99");
  if (sinProvincia.length > 0) avisos.push(`${plural(sinProvincia.length, "tercero sin provincia", "terceros sin provincia")} (${sinProvincia.map((l) => String(l.nombre)).join(", ")}): completa el código postal en su ficha antes de presentar.`);
  const sinNif = [...lista(m, "clientes"), ...lista(m, "proveedores")].filter((l) => !l.nif);
  if (sinNif.length > 0) avisos.push(`${plural(sinNif.length, "tercero sin NIF no entra", "terceros sin NIF no entran")} en el fichero: ${sinNif.map((l) => String(l.nombre)).join(", ")}.`);
  return avisos;
}

/** Las facturas cuya fecha y cuyo IVA caen en trimestres distintos: por ellas el 303 no coincide con sumar las facturas del trimestre. */
function avisos303(d: Resp): string[] {
  const m = (d.modelo303 ?? {}) as Row;
  const deOtraFecha = Number(m.facturasDeOtraFecha ?? 0);
  const deOtroTrimestre = Number(m.facturasDeOtroTrimestre ?? 0);
  const avisos: string[] = [];
  if (deOtraFecha > 0) avisos.push(`${plural(deOtraFecha, "factura con fecha de otro trimestre incluida por fecha de entrega", "facturas con fecha de otro trimestre incluidas por fecha de entrega")}: ${eur(Number(m.cuotaDeOtraFecha ?? 0))} de IVA.`);
  if (deOtroTrimestre > 0) avisos.push(`${plural(deOtroTrimestre, "factura con fecha de este trimestre excluida por fecha de entrega", "facturas con fecha de este trimestre excluidas por fecha de entrega")} (${eur(Number(m.cuotaDeOtroTrimestre ?? 0))} de IVA).`);
  return avisos;
}

function avisos349(d: Resp): string[] {
  const negativos = lista(d, "negativos");
  return negativos.length > 0
    ? [`${plural(negativos.length, "operador tiene", "operadores tienen")} base negativa en el trimestre (${negativos.map((o) => `${String(o.nombre)} ${String(o.nifIva)}`).join(", ")}) por abonos sin factura rectificada: no se incluyen en el fichero.`]
    : [];
}
const COLUMNAS_349 = [col("clave", "Clave"), col("nifIva", "NIF-IVA"), col("nombre", "Operador"), col("baseImponible", "Base imponible", "moneda")];
/** El libro de recibidas, con una fila por cada tipo de la factura: su registro, qué documento la respalda y, aparte del IVA, la compensación pagada al agricultor del REAGP. */
const libroRecibidas = (impuesto: "IVA" | "IGIC") => (d: Resp): ColumnaInforme[] => {
  const filas = lista(d, "asientos");
  const con = (campo: string) => filas.some((f) => f[campo]);
  return [col("registro", "Registro"), col("fecha", "Fecha", "fecha"), col("fechaExpedicion", "Expedición", "fecha"), ...(con("fechaOperacion") ? [col("fechaOperacion", "Operación", "fecha")] : []),
    col("documento", "Documento"), col("tipoDocumento", "Tipo"), ...(con("rectifica") ? [col("rectifica", "Rectifica a")] : []), col("tercero", "Tercero"), col("nif", "NIF"), ...(con("operacion") ? [col("operacion", "Régimen")] : []),
    col("base", "Base", "moneda"), col("porcentaje", "%", "porcentaje"), col("cuota", `Cuota ${impuesto}`, "moneda"), col("cuotaDeducible", "Deducible", "moneda"),
    ...(con("recargo") ? [col("recargo", "Recargo", "moneda")] : []), ...(con("compensacion") ? [col("compensacion", "Compensación", "moneda")] : [])];
};
/** Lo que autoliquida la empresa en sus compras, si lo hay en el periodo. */
const autoliquidado = (m: Row, casillas: boolean): Row[] => {
  const con = (texto: string, casilla: number) => casillas ? `${texto} (casilla ${casilla})` : texto;
  return [
    ...(m.intracomunitariaBase ? [{ concepto: con("Adquisiciones intracomunitarias · base", 10), importe: m.intracomunitariaBase }, { concepto: con("Adquisiciones intracomunitarias · cuota", 11), importe: m.intracomunitariaCuota }] : []),
    ...(m.inversionBase ? [{ concepto: con("Inversión del sujeto pasivo · base", 12), importe: m.inversionBase }, { concepto: con("Inversión del sujeto pasivo · cuota", 13), importe: m.inversionCuota }] : []),
    ...(m.comprasRectificadasBase ? [{ concepto: con("Compras autoliquidadas rectificadas · base", casillas ? 14 : 29), importe: m.comprasRectificadasBase }, { concepto: con("Compras autoliquidadas rectificadas · cuota", casillas ? 15 : 30), importe: m.comprasRectificadasCuota }] : []),
    { concepto: "Total devengado", importe: m.totalDevengado }];
};
const deducibleAparte = (m: Row, casillas: boolean): Row[] => [
  ...(m.importacionBase || m.importacionCuota ? [{ concepto: `IVA deducible en importaciones · base${casillas ? " (casilla 32)" : ""}`, importe: m.importacionBase },
    { concepto: `IVA deducible en importaciones · cuota${casillas ? " (casilla 33)" : ""}`, importe: m.importacionCuota }] : []),
  ...(m.intracomunitariaDeducibleBase ? [{ concepto: `IVA deducible en adquisiciones intracomunitarias · base${casillas ? " (casilla 36)" : ""}`, importe: m.intracomunitariaDeducibleBase },
    { concepto: `IVA deducible en adquisiciones intracomunitarias · cuota${casillas ? " (casilla 37)" : ""}`, importe: m.intracomunitariaDeducibleCuota }] : []),
  ...(m.deduccionesRectificadasBase || m.deduccionesRectificadasCuota
    ? [{ concepto: `Rectificación de deducciones · base (casilla ${casillas ? 40 : 639})`, importe: m.deduccionesRectificadasBase },
      { concepto: `Rectificación de deducciones · cuota (casilla ${casillas ? 41 : 62})`, importe: m.deduccionesRectificadasCuota }] : [])];
/** El IVA a la importación que no se ingresó en la aduana: se paga con la declaración. */
const importacionDiferida = (m: Row, casillas: boolean): Row[] => (m.importacionDiferida ? [{ concepto: `IVA a la importación liquidado por la aduana, pendiente de ingreso${casillas ? " (casilla 77)" : ""}`, importe: m.importacionDiferida }] : []);
/** Los operadores del trimestre y, debajo, lo que corrige de otros: cuánto es ahora todo lo de aquel periodo y cuánto se declaró. */
const filas349 = (d: Resp): Row[] => [...lista(d, "operadores"),
  ...lista(d, "rectificaciones").map((r) => ({ clave: r.clave, nifIva: r.nifIva, nombre: r.nombre, corrige: `${String(r.periodo)} de ${String(r.ejercicio)}`, baseRectificada: r.baseRectificada, baseAnterior: r.baseAnterior }))];

/** Liquidación del IGIC de un trimestre o del año; sin operaciones con IGIC en el periodo, nada. */
const liquidacionIgic = (d: Resp): Row[] => {
  const m = d.igic as Row | null | undefined;
  return m ? [
    { concepto: "IGIC devengado · base", importe: m.devengadoBase }, { concepto: "IGIC devengado · cuota", importe: m.devengadoCuota },
    { concepto: "IGIC deducible · base", importe: m.deducibleBase }, { concepto: "IGIC deducible · cuota", importe: m.deducibleCuota },
    { concepto: "Resultado", importe: m.resultado }] : [];
};

/** Los de ventas y compras se ven en su pantalla, donde se cambian el periodo, las filas y las medidas. */
const ANALISIS: Record<string, { ruta: string; etiqueta: string }[]> = {
  Comercial: [
    { ruta: "/analisis-ventas", etiqueta: "Análisis de ventas" },
    { ruta: "/analisis-ventas?informe=ventas-cliente", etiqueta: "Ventas por cliente" },
    { ruta: "/analisis-ventas?informe=ventas-articulo", etiqueta: "Ventas por artículo" },
    { ruta: "/analisis-ventas?informe=ventas-comercial", etiqueta: "Ventas por comercial" },
    { ruta: "/analisis-ventas?informe=margen-articulo", etiqueta: "Rentabilidad por artículo" },
    { ruta: "/analisis-ventas?informe=evolucion-mensual", etiqueta: "Evolución mensual de ventas" },
    { ruta: "/analisis-ventas?informe=abc-clientes", etiqueta: "Análisis ABC de clientes" },
    { ruta: "/analisis-ventas?informe=abc-articulos", etiqueta: "Análisis ABC de artículos" },
  ],
  Compras: [
    { ruta: "/analisis-compras", etiqueta: "Análisis de compras" },
    { ruta: "/analisis-compras?informe=compras-proveedor", etiqueta: "Compras por proveedor" },
    { ruta: "/analisis-compras?informe=compras-articulo", etiqueta: "Compras por artículo" },
    { ruta: "/analisis-compras?informe=compras-familia", etiqueta: "Compras por familia" },
    { ruta: "/analisis-compras?informe=compras-evolucion", etiqueta: "Evolución mensual de compras" },
    { ruta: "/analisis-compras?informe=precio-articulo", etiqueta: "Precios de compra por artículo y proveedor" },
    { ruta: "/analisis-compras?informe=cumplimiento-proveedor", etiqueta: "Cumplimiento de los proveedores" },
    { ruta: "/analisis-compras?informe=devoluciones-compra-causa", etiqueta: "Devoluciones a proveedores por causa" },
    { ruta: "/pendientes-compra", etiqueta: "Documentos de compra pendientes" },
  ],
};

const CATALOGO: DefInforme[] = [
  { clave: "comisiones", etiqueta: "Comisiones de comerciales", categoria: "Comercial", ruta: "/informes/comisiones", filtro: "rango",
    columnas: [col("codigo", "Código"), col("comercial", "Comercial"), col("tipo", "Clase"), col("responsable", "Depende de"), col("comisionPorcentaje", "% general", "porcentaje"),
      col("numFacturas", "Facturas", "numero"), col("baseFacturada", "Base facturada", "moneda"), col("porcentajeMedio", "% medio", "porcentaje"), col("comision", "Comisión", "moneda")],
    extraer: (d) => lista(d, "comerciales") },
  { clave: "beneficio", etiqueta: "Beneficio del periodo", categoria: "Resultados", ruta: "/informes/beneficio", filtro: "rango",
    columnas: [col("descripcion", "Artículo"), col("cantidad", "Cantidad", "numero"), col("ingresos", "Ingresos", "moneda"), col("coste", "Coste", "moneda"), col("margen", "Margen", "moneda")],
    extraer: (d) => lista(d, "porProducto") },
  { clave: "periodo-medio", etiqueta: "Periodo medio de cobro/pago", categoria: "Resultados", ruta: "/informes/periodo-medio", filtro: "rango",
    columnas: [col("ventas", "Ventas", "moneda"), col("diasCobro", "Días cobro (DSO)", "numero"), col("compras", "Compras", "moneda"), col("diasPago", "Días pago (DPO)", "numero"), col("cicloCaja", "Ciclo de caja", "numero")],
    extraer: (d) => [d], totales: false },
  { clave: "rotacion-stock", etiqueta: "Rotación de stock", categoria: "Inventario", ruta: "/informes/rotacion-stock", filtro: "rango",
    columnas: [col("nombre", "Artículo"), col("unidadesVendidas", "Salida", "numero"), col("stockActual", "Existencias", "numero"), col("rotacion", "Rotación anual", "numero"), col("diasCobertura", "Días de cobertura", "numero")],
    extraer: (d) => lista(d, "articulos"), totales: false },
  { clave: "aging-cartera", etiqueta: "Aging de cartera", categoria: "Tesorería", ruta: "/informes/aging-cartera", filtro: "ninguno",
    columnas: [col("tramo", "Tramo"), col("numDocumentos", "Documentos", "numero"), col("importe", "Importe", "moneda")],
    // Lo que tienen a favor los clientes va en su fila y en negativo: el total es lo que deben entre todos.
    extraer: (d) => [...lista(d, "tramos"), ...(Number(d.aFavor) > 0 ? [{ tramo: "A favor de los clientes", numDocumentos: null, importe: -Number(d.aFavor) }] : [])] },
  { clave: "cierre-caja", etiqueta: "Cierre de caja (diario)", categoria: "Tesorería", ruta: "/informes/cierre-caja", filtro: "dia",
    columnas: [col("metodo", "Método"), col("numero", "Operaciones", "numero"), col("importe", "Importe", "moneda")],
    extraer: (d) => lista(d, "cobrosPorMetodo") },
  { clave: "extracto-tercero", etiqueta: "Extracto de tercero", categoria: "Tesorería", ruta: "/informes/extracto-tercero", filtro: "extracto",
    columnas: [col("fecha", "Fecha", "fecha"), col("documento", "Documento"), col("total", "Total", "moneda"), col("liquidado", "Liquidado", "moneda"), col("pendiente", "Pendiente", "moneda"), col("estado", "Estado")],
    extraer: (d) => lista(d, "lineas") },

  // ---------------------------------------------------------------- Fiscal / AEAT
  { clave: "libro-iva", etiqueta: "Libro registro de IVA", categoria: "Fiscal · AEAT", ruta: "/informes/libro-iva", filtro: "libroiva",
    columnas: libroExpedidas("Cuota IVA"),
    columnasPara: (d) => d.tipo === "Soportado" ? libroRecibidas("IVA")(d) : libroExpedidas("Cuota IVA"),
    extraer: (d) => lista(d, "asientos"),
    fichero: { etiqueta: "Descargar CSV", ruta: () => "/informes/libro-iva/csv", nombre: (f) => `libro-iva-${f.tipoLibro.toLowerCase()}.csv` } },
  { clave: "modelo-303", etiqueta: "Modelo 303 · IVA trimestral", categoria: "Fiscal · AEAT", ruta: "/informes/resumen-trimestral", filtro: "trimestre", totales: false,
    columnas: [col("concepto", "Concepto"), col("importe", "Importe", "moneda")],
    extraer: (d) => { const m = (d.modelo303 ?? {}) as Row; const p = (d.modelo130 ?? {}) as Row; return [
      { concepto: "IVA devengado · base", importe: m.ivaDevengadoBase }, { concepto: "IVA devengado · cuota", importe: m.ivaDevengadoCuota },
      { concepto: "De ello, rectificativas · base (casilla 14)", importe: m.rectificativasBase }, { concepto: "De ello, rectificativas · cuota (casilla 15)", importe: m.rectificativasCuota },
      ...autoliquidado(m, true),
      { concepto: "IVA deducible · base (casilla 28)", importe: m.ivaDeducibleBase }, { concepto: "IVA deducible · cuota (casilla 29)", importe: m.ivaDeducibleCuota },
      ...deducibleAparte(m, true),
      { concepto: "Compras a agricultores del REAGP · base", importe: m.comprasReagpBase },
      { concepto: "Compensaciones REAGP (casilla 42)", importe: m.compensacionesReagp }, { concepto: "Total a deducir", importe: m.totalADeducir },
      ...importacionDiferida(m, true),
      { concepto: "Resultado modelo 303", importe: m.resultado }, { concepto: "Pago fraccionado IRPF (modelo 130)", importe: p.resultado }]; },
    avisos: avisos303,
    fichero: { etiqueta: "Descargar CSV", ruta: () => "/informes/modelo-303/csv", nombre: (f) => `modelo-303-${f.anio}-${f.trimestre}T.csv` } },
  { clave: "modelo-390", etiqueta: "Modelo 390 · IVA anual", categoria: "Fiscal · AEAT", ruta: "/informes/declaracion-anual", filtro: "anio-solo", totales: false,
    columnas: [col("concepto", "Concepto"), col("importe", "Importe", "moneda")],
    extraer: (d) => { const m = (d.modelo390 ?? {}) as Row; return [
      { concepto: "IVA devengado · base", importe: m.ivaDevengadoBase }, { concepto: "IVA devengado · cuota", importe: m.ivaDevengadoCuota },
      { concepto: "De ello, rectificativas · base (casilla 29)", importe: m.rectificativasBase }, { concepto: "De ello, rectificativas · cuota (casilla 30)", importe: m.rectificativasCuota },
      ...autoliquidado(m, false),
      { concepto: "IVA deducible · base", importe: m.ivaDeducibleBase }, { concepto: "IVA deducible · cuota", importe: m.ivaDeducibleCuota },
      ...deducibleAparte(m, false),
      { concepto: "Compras que originan compensaciones REAGP (casilla 60)", importe: m.comprasReagpBase },
      { concepto: "Compensaciones REAGP (casilla 61)", importe: m.compensacionesReagp }, { concepto: "Total a deducir", importe: m.totalADeducir },
      ...importacionDiferida(m, false),
      { concepto: "Resultado anual (390)", importe: m.resultado }]; },
    fichero: { etiqueta: "Descargar CSV", ruta: () => "/informes/modelo-390/csv", nombre: (f) => `modelo-390-${f.anio}.csv` } },
  { clave: "libro-igic", etiqueta: "Libro registro de IGIC", categoria: "Fiscal · Canarias", ruta: "/informes/libro-iva", filtro: "libroiva", igic: true, parametros: { impuesto: "IGIC" },
    columnas: libroExpedidas("Cuota IGIC"),
    columnasPara: (d) => d.tipo === "Soportado" ? libroRecibidas("IGIC")(d) : libroExpedidas("Cuota IGIC"),
    extraer: (d) => lista(d, "asientos"),
    fichero: { etiqueta: "Descargar CSV", ruta: () => "/informes/libro-iva/csv", nombre: (f) => `libro-igic-${f.tipoLibro.toLowerCase()}.csv` } },
  { clave: "igic-trimestral", etiqueta: "IGIC trimestral (modelo 420)", categoria: "Fiscal · Canarias", ruta: "/informes/resumen-trimestral", filtro: "trimestre", totales: false, igic: true,
    columnas: [col("concepto", "Concepto"), col("importe", "Importe", "moneda")],
    extraer: liquidacionIgic,
    fichero: { etiqueta: "Descargar CSV", ruta: () => "/informes/igic/csv", nombre: (f) => `igic-420-${f.anio}-${f.trimestre}T.csv` } },
  { clave: "igic-anual", etiqueta: "IGIC anual (modelo 425)", categoria: "Fiscal · Canarias", ruta: "/informes/declaracion-anual", filtro: "anio-solo", totales: false, igic: true,
    columnas: [col("concepto", "Concepto"), col("importe", "Importe", "moneda")],
    extraer: liquidacionIgic,
    fichero: { etiqueta: "Descargar CSV", ruta: () => "/informes/igic/csv", nombre: (f) => `igic-425-${f.anio}.csv` } },
  { clave: "modelo-111", etiqueta: "Modelo 111 · IRPF trimestral", categoria: "Fiscal · AEAT", ruta: "/informes/modelo-111", filtro: "trimestre", totales: false,
    columnas: [col("concepto", "Concepto"), col("importe", "Importe", "moneda")],
    extraer: (d) => [{ concepto: "Base de las percepciones", importe: d.basePercepciones }, { concepto: "Retenciones", importe: d.retenciones }, { concepto: "Total a ingresar", importe: d.totalAIngresar }],
    fichero: { etiqueta: "Descargar CSV", ruta: () => "/informes/modelo-111/csv", nombre: (f) => `modelo-111-${f.anio}-${f.trimestre}T.csv` } },
  { clave: "modelo-115", etiqueta: "Modelo 115 · Retenciones de alquileres", categoria: "Fiscal · AEAT", ruta: "/informes/modelo-115", filtro: "trimestre", totales: false,
    ayuda: "Retenciones practicadas a los arrendadores de inmuebles urbanos (gastos con clave de retención ARR).",
    columnas: [col("concepto", "Concepto"), col("importe", "Importe", "moneda")],
    extraer: (d) => [{ concepto: "Base de las retenciones", importe: d.baseRetenciones }, { concepto: "Retenciones", importe: d.retenciones }, { concepto: "Total a ingresar", importe: d.totalAIngresar }],
    fichero: { etiqueta: "Descargar CSV", ruta: () => "/informes/modelo-115/csv", nombre: (f) => `modelo-115-${f.anio}-${f.trimestre}T.csv` } },
  { clave: "modelo-190", etiqueta: "Modelo 190 · IRPF anual", categoria: "Fiscal · AEAT", ruta: "/informes/modelo-190", filtro: "anio-solo",
    columnas: [col("nombre", "Perceptor"), col("nif", "NIF"), col("provincia", "Provincia"), col("claveSubclave", "Clave"), col("basePercepciones", "Base", "moneda"), col("retenciones", "Retenciones", "moneda")],
    extraer: (d) => lista(d, "perceptores").map((p) => ({ ...p, claveSubclave: `${String(p.clave ?? "")}${String(p.subclave ?? "")}` })),
    fichero: { etiqueta: "Descargar fichero AEAT", ruta: () => "/informes/modelo-190/fichero", nombre: (f) => `modelo-190-${f.anio}.txt`, aeat: "190" } },
  { clave: "modelo-349", etiqueta: "Modelo 349 · Intracomunitarias", categoria: "Fiscal · AEAT", ruta: "/informes/modelo-349", filtro: "trimestre",
    columnas: COLUMNAS_349, extraer: filas349, avisos: avisos349,
    columnasPara: (d) => lista(d, "rectificaciones").length === 0 ? COLUMNAS_349 : [...COLUMNAS_349.map((c) => ({ ...c, enBlanco: true })), { ...col("corrige", "Corrige el"), enBlanco: true },
      { ...col("baseRectificada", "Base rectificada", "moneda"), enBlanco: true }, { ...col("baseAnterior", "Base declarada", "moneda"), enBlanco: true }],
    fichero: { etiqueta: "Descargar fichero AEAT", ruta: () => "/informes/modelo-349/fichero", nombre: (f) => `modelo-349-${f.anio}-${f.trimestre}T.txt`, aeat: "349" } },
  { clave: "modelo-347", etiqueta: "Modelo 347 · Operaciones +3.005 €", categoria: "Fiscal · AEAT", ruta: "/informes/declaracion-anual", filtro: "anio-solo",
    columnas: [col("nombre", "Tercero"), col("nif", "NIF"), col("claveOperacion", "Clave"), col("codigoProvincia", "Prov."),
      col("t1", "1T", "moneda"), col("t2", "2T", "moneda"), col("t3", "3T", "moneda"), col("t4", "4T", "moneda"), col("importeAnual", "Importe anual", "moneda")],
    extraer: (d) => [...lista(modelo347(d), "clientes"), ...lista(modelo347(d), "proveedores")],
    avisos: avisos347,
    ayuda: "Terceros con operaciones superiores a 3.005,06 € en el año (IVA incluido). Clave B: ventas · A: compras.",
    fichero: { etiqueta: "Descargar fichero AEAT", ruta: () => "/informes/modelo-347/fichero", nombre: (f) => `modelo-347-${f.anio}.txt`, aeat: "347" } },
  { clave: "sii", etiqueta: "SII · Libros registro (XML)", categoria: "Fiscal · AEAT", ruta: "/informes/sii", filtro: "sii", soloFichero: true, columnas: [], extraer: () => [],
    ayuda: "Suministro Inmediato de Información: libro registro de facturas emitidas o recibidas en formato XML (SOAP AEAT) por mes.",
    fichero: { etiqueta: "Descargar XML", ruta: () => "/informes/sii", nombre: (f) => `sii-${f.tipoSii.toLowerCase()}-${f.anio}-${String(f.periodo).padStart(2, "0")}.xml` } },
];

const inicioAnio = () => `${anioActual()}-01-01`;

interface Filtros { desde: string; hasta: string; dia: string; anio: string; tipoTercero: string; terceroId: string; trimestre: string; tipoLibro: string; tipoSii: string; periodo: string; }
const filtrosIniciales = (): Filtros => ({ desde: inicioAnio(), hasta: hoyIso(), dia: hoyIso(), anio: String(anioActual()), tipoTercero: "Cliente", terceroId: "", trimestre: "1", tipoLibro: "Repercutido", tipoSii: "Emitidas", periodo: "1" });

interface Tercero { id: string; nombre: string; }
interface Vista { id: string; pantalla: string; nombre: string; configuracionJson: string; compartida: boolean; predeterminada: boolean; mia: boolean; }

function descargarBlob(blob: Blob, nombre: string) {
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url; a.download = nombre;
  document.body.appendChild(a); a.click(); a.remove(); URL.revokeObjectURL(url);
}
function cabeceraAuth(): Record<string, string> {
  const token = sesion.token;
  return token ? { Authorization: "Bearer " + token } : {};
}
async function descargarPdf(body: unknown, nombre: string) {
  const resp = await fetch("/informes/pdf", { method: "POST", headers: { "Content-Type": "application/json", ...cabeceraAuth() }, body: JSON.stringify(body) });
  if (!resp.ok) throw new Error(`No se pudo generar el PDF (HTTP ${resp.status}).`);
  descargarBlob(await resp.blob(), nombre);
}
async function descargarFichero(ruta: string, nombre: string) {
  const resp = await fetch(ruta, { headers: { ...cabeceraAuth() } });
  if (!resp.ok) {
    // El servidor explica por qué no puede generarlo (p. ej. gastos sin nº de factura para el SII).
    let mensaje = `No se pudo generar el fichero (HTTP ${resp.status}).`;
    try {
      const problema = (await resp.json()) as { title?: string };
      if (problema?.title) mensaje = problema.title;
    } catch {
      /* respuesta sin cuerpo JSON */
    }
    throw new Error(mensaje);
  }
  descargarBlob(await resp.blob(), nombre);
}

/** Informe que pide la dirección: ?informe=modelo-303, o ?categoria=fiscal (el primero de Fiscal · AEAT, «Modelos oficiales»). */
function informeDeConsulta(informe: string, categoria: string): string | undefined {
  const d = CATALOGO.find((x) => x.clave === informe) ?? (categoria === "fiscal" ? CATALOGO.find((x) => x.categoria === "Fiscal · AEAT") : undefined);
  return d?.clave;
}

export function Informes() {
  const toast = useToast();
  const ir = useIr();
  const consulta = useConsulta();
  const informePedido = consulta.get("informe") ?? "";
  const categoriaPedida = consulta.get("categoria") ?? "";
  const [claveSel, setClaveSel] = useState(() => informeDeConsulta(informePedido, categoriaPedida) ?? CATALOGO[0].clave);
  // La pantalla sigue viva en su pestaña: un enlace nuevo del menú cambia de informe.
  useEffect(() => {
    const clave = informeDeConsulta(informePedido, categoriaPedida);
    if (clave) setClaveSel(clave);
  }, [informePedido, categoriaPedida]);
  const [filtros, setFiltros] = useState<Filtros>(filtrosIniciales());
  const [dto, setDto] = useState<Resp | null>(null);
  const [filas, setFilas] = useState<Row[] | null>(null);
  const [cargando, setCargando] = useState(false);
  const [error, setError] = useState("");
  const [clientes, setClientes] = useState<Tercero[]>([]);
  const [proveedores, setProveedores] = useState<Tercero[]>([]);
  const [vistas, setVistas] = useState<Vista[]>([]);
  const [guardarVista, setGuardarVista] = useState(false);
  const [vistaForm, setVistaForm] = useState({ nombre: "", compartir: false });
  const [enviar, setEnviar] = useState(false);
  const [emailForm, setEmailForm] = useState({ email: "", asunto: "", cuerpo: "" });
  const [presentacion, setPresentacion] = useState<{ justificante: string; sustituye: string; contacto: string } | null>(null);

  // Los informes del IGIC solo salen en las empresas que lo usan (o si se llega a uno por su enlace).
  const { impuestos } = useImpuestos();
  const conIgic = impuestos.some((i) => esIgic(i.codigo));
  const visibles = useMemo(() => CATALOGO.filter((d) => !d.igic || conIgic || d.clave === claveSel), [conIgic, claveSel]);
  const categorias = [...new Set([...(ir ? Object.keys(ANALISIS) : []), ...visibles.map((d) => d.categoria)])];

  const analisisDe = (categoria: string) => (ir ? ANALISIS[categoria] ?? [] : []);
  const def = useMemo(() => CATALOGO.find((d) => d.clave === claveSel)!, [claveSel]);

  useEffect(() => {
    api.get<Tercero[]>("/clientes").then(setClientes).catch(() => setClientes([]));
    api.get<Tercero[]>("/proveedores").then(setProveedores).catch(() => setProveedores([]));
  }, []);

  const cargarVistas = useCallback(() => {
    api.get<Vista[]>(`/informes/vistas?pantalla=${claveSel}`).then(setVistas).catch(() => setVistas([]));
  }, [claveSel]);
  useEffect(() => { cargarVistas(); setDto(null); setFilas(null); setError(""); }, [cargarVistas]);

  function construirQuery(f: Filtros = filtros): string {
    const q = new URLSearchParams(def.parametros);
    if (def.filtro === "rango" || def.filtro === "extracto") { q.set("desde", f.desde); q.set("hasta", f.hasta); }
    if (def.filtro === "libroiva") { q.set("tipo", f.tipoLibro); q.set("desde", f.desde); q.set("hasta", f.hasta); }
    if (def.filtro === "dia") q.set("dia", f.dia);
    if (def.filtro === "anio-solo") q.set("anio", String(Number(f.anio) || anioActual()));
    if (def.filtro === "trimestre") { q.set("anio", String(Number(f.anio) || anioActual())); q.set("trimestre", f.trimestre); }
    if (def.filtro === "sii") { q.set("tipo", f.tipoSii); q.set("ejercicio", String(Number(f.anio) || anioActual())); q.set("periodo", f.periodo); }
    if (def.filtro === "extracto") { q.set("tipo", f.tipoTercero); q.set("terceroId", f.terceroId); }
    const s = q.toString();
    return s ? `?${s}` : "";
  }

  async function bajarFichero(extra?: Record<string, string>) {
    if (!def.fichero) return;
    const q = construirQuery();
    const adicional = new URLSearchParams(Object.entries(extra ?? {}).filter(([, v]) => v.trim() !== "").map(([k, v]) => [k, v.trim()])).toString();
    const query = adicional ? (q ? `${q}&${adicional}` : `?${adicional}`) : q;
    return descargarFichero(def.fichero.ruta(filtros) + query, def.fichero.nombre(filtros))
      .then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
  }
  function pedirFichero() {
    if (def.fichero?.aeat) setPresentacion({ justificante: "", sustituye: "", contacto: "" });
    else void bajarFichero();
  }
  async function hacerFicheroAeat() {
    if (!presentacion) return;
    if (await bajarFichero(presentacion)) setPresentacion(null);
  }

  const generar = useCallback(async () => {
    if (def.soloFichero) return;
    if (def.filtro === "extracto" && !filtros.terceroId) { toast("Selecciona un tercero.", "err"); return; }
    setCargando(true); setError("");
    try {
      const r = await api.get<Resp>(`${def.ruta}${construirQuery()}`);
      setDto(r); setFilas(def.extraer(r));
    } catch (e) {
      setError((e as Error).message); setDto(null); setFilas(null);
    } finally {
      setCargando(false);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [def, filtros]);

  const columnas = useMemo(() => (dto && def.columnasPara ? def.columnasPara(dto) : def.columnas), [dto, def]);

  const subtitulo = useMemo(() => {
    if (!dto) return "";
    if (dto.desde && dto.hasta) return `Del ${fecha(dto.desde)} al ${fecha(dto.hasta)}`;
    if (def.filtro === "dia") return `Día ${fecha(filtros.dia)}`;
    return "";
  }, [dto, def, filtros]);

  async function hacerPdf() {
    if (!filas) return;
    const body = { titulo: def.etiqueta, subtitulo, columnas: columnasPdf(columnas), filas: filasTexto(columnas, filas) };
    await descargarPdf(body, `${def.clave}.pdf`).catch((e: Error) => toast(e.message, "err"));
  }
  async function hacerEnviar() {
    if (!filas) return;
    const informe = { titulo: def.etiqueta, subtitulo, columnas: columnasPdf(columnas), filas: filasTexto(columnas, filas) };
    const r = await api.post("/informes/pdf/email", { email: emailForm.email.trim(), asunto: emailForm.asunto.trim() || null, cuerpo: emailForm.cuerpo.trim() || null, informe })
      .then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
    if (!r) return;
    setEnviar(false); setEmailForm({ email: "", asunto: "", cuerpo: "" });
    toast("Informe enviado por correo.", "ok");
  }
  async function hacerGuardarVista() {
    const r = await api.post("/informes/vistas", { pantalla: claveSel, nombre: vistaForm.nombre.trim(), configuracion: JSON.stringify(filtros), compartir: vistaForm.compartir, predeterminada: false })
      .then(() => true).catch((e: Error) => { toast(e.message, "err"); return false; });
    if (!r) return;
    setGuardarVista(false); setVistaForm({ nombre: "", compartir: false });
    toast("Vista guardada.", "ok"); cargarVistas();
  }
  function aplicarVista(v: Vista) {
    try {
      const cfg = JSON.parse(v.configuracionJson) as Partial<Filtros>;
      setFiltros({ ...filtrosIniciales(), ...cfg });
      toast(`Vista «${v.nombre}» aplicada. Pulsa Generar.`, "ok");
    } catch { toast("La vista no se pudo leer.", "err"); }
  }
  async function borrarVista(v: Vista) {
    await api.del(`/informes/vistas/${v.id}`).catch((e: Error) => toast(e.message, "err"));
    toast("Vista eliminada.", "ok"); cargarVistas();
  }

  const tercerosDisp = filtros.tipoTercero === "Proveedor" ? proveedores : clientes;

  return (
    <div className="pagina-informes">
      <div className="elige-informe">
        <label htmlFor="inf_cual">Informe</label>
        <select id="inf_cual" value={claveSel} onChange={(e) => (e.target.value.startsWith("/") ? ir?.(e.target.value) : setClaveSel(e.target.value))}>
          {categorias.map((cat) => <optgroup key={cat} label={cat}>{analisisDe(cat).map((a) => <option key={a.ruta} value={a.ruta}>{a.etiqueta}</option>)}{visibles.filter((d) => d.categoria === cat).map((d) => <option key={d.clave} value={d.clave}>{d.etiqueta}</option>)}</optgroup>)}
        </select>
      </div>
      <aside className="catalogo-informes">
        <h2 style={{ fontSize: 14, margin: "4px 8px 10px", color: "var(--muted)" }}>Informes</h2>
        {categorias.map((cat) => (
          <div key={cat} style={{ marginBottom: 10 }}>
            <div className="muted" style={{ fontSize: 11, textTransform: "uppercase", letterSpacing: ".04em", padding: "4px 8px" }}>{cat}</div>
            {analisisDe(cat).map((a) => <button key={a.ruta} className="enlace-informe" onClick={() => ir?.(a.ruta)}>{a.etiqueta}</button>)}
            {visibles.filter((d) => d.categoria === cat).map((d) => (
              <button key={d.clave} onClick={() => setClaveSel(d.clave)}
                style={{ display: "block", width: "100%", textAlign: "left", font: "inherit", fontSize: 13, padding: "7px 8px", borderRadius: 4, border: "none", cursor: "pointer", background: d.clave === claveSel ? "var(--accent-soft)" : "transparent", boxShadow: d.clave === claveSel ? "inset 3px 0 0 var(--accent)" : "none", color: "inherit", fontWeight: d.clave === claveSel ? 600 : 400 }}>
                {d.etiqueta}
              </button>
            ))}
          </div>
        ))}
      </aside>

      <main style={{ minWidth: 0 }}>
        <h1 style={{ marginTop: 0 }}>{def.etiqueta}</h1>

        <div style={{ display: "flex", gap: 12, alignItems: "flex-end", flexWrap: "wrap", marginBottom: 12 }}>
          {(def.filtro === "rango" || def.filtro === "extracto" || def.filtro === "libroiva") && <>
            <div><label htmlFor="inf_d">Desde</label><input id="inf_d" type="date" value={filtros.desde} onChange={(e) => setFiltros({ ...filtros, desde: e.target.value })} /></div>
            <div><label htmlFor="inf_h">Hasta</label><input id="inf_h" type="date" value={filtros.hasta} onChange={(e) => setFiltros({ ...filtros, hasta: e.target.value })} /></div>
          </>}
          {def.filtro === "libroiva" && <div><label htmlFor="inf_li">Libro</label><select id="inf_li" value={filtros.tipoLibro} onChange={(e) => setFiltros({ ...filtros, tipoLibro: e.target.value })}><option value="Repercutido">Repercutido (emitidas)</option><option value="Soportado">Soportado (recibidas)</option></select></div>}
          {def.filtro === "dia" && <div><label htmlFor="inf_dia">Día</label><input id="inf_dia" type="date" value={filtros.dia} onChange={(e) => setFiltros({ ...filtros, dia: e.target.value })} /></div>}
          {(def.filtro === "anio-solo" || def.filtro === "trimestre" || def.filtro === "sii") && <div><label htmlFor="inf_a">Ejercicio</label><input id="inf_a" type="number" style={{ width: 110 }} value={filtros.anio} onChange={(e) => setFiltros({ ...filtros, anio: e.target.value })} /></div>}
          {def.filtro === "trimestre" && <div><label htmlFor="inf_tr">Trimestre</label><select id="inf_tr" value={filtros.trimestre} onChange={(e) => setFiltros({ ...filtros, trimestre: e.target.value })}>{[1, 2, 3, 4].map((t) => (<option key={t} value={String(t)}>{t}T</option>))}</select></div>}
          {def.filtro === "sii" && <>
            <div><label htmlFor="inf_si">Libro SII</label><select id="inf_si" value={filtros.tipoSii} onChange={(e) => setFiltros({ ...filtros, tipoSii: e.target.value })}><option value="Emitidas">Emitidas</option><option value="Recibidas">Recibidas</option></select></div>
            <div><label htmlFor="inf_pe">Periodo (mes)</label><select id="inf_pe" value={filtros.periodo} onChange={(e) => setFiltros({ ...filtros, periodo: e.target.value })}>{Array.from({ length: 12 }, (_, i) => i + 1).map((m) => (<option key={m} value={String(m)}>{String(m).padStart(2, "0")}</option>))}</select></div>
          </>}
          {def.filtro === "extracto" && <>
            <div><label htmlFor="inf_tt">Tipo</label><select id="inf_tt" value={filtros.tipoTercero} onChange={(e) => setFiltros({ ...filtros, tipoTercero: e.target.value, terceroId: "" })}><option value="Cliente">Cliente</option><option value="Proveedor">Proveedor</option></select></div>
            <div><label htmlFor="inf_ter">Tercero</label><select id="inf_ter" value={filtros.terceroId} onChange={(e) => setFiltros({ ...filtros, terceroId: e.target.value })}><option value="">— Selecciona —</option>{tercerosDisp.map((t) => (<option key={t.id} value={t.id}>{t.nombre}</option>))}</select></div>
          </>}
          {!def.soloFichero && <button className="btn" onClick={generar} disabled={cargando}>{cargando ? "Generando…" : "Generar"}</button>}
          {def.fichero && <button className={def.soloFichero ? "btn" : "btn secondary"} onClick={pedirFichero}>{def.fichero.etiqueta}</button>}
        </div>
        {def.ayuda && <p className="muted" style={{ fontSize: 13, marginTop: -4, marginBottom: 12 }}>{def.ayuda}</p>}

        {vistas.length > 0 && (
          <div style={{ display: "flex", gap: 6, flexWrap: "wrap", alignItems: "center", marginBottom: 12 }}>
            <span className="muted" style={{ fontSize: 12 }}>Vistas:</span>
            {vistas.map((v) => (
              <span key={v.id} style={{ display: "inline-flex", alignItems: "center", gap: 4, border: "1px solid var(--line)", borderRadius: 999, padding: "2px 4px 2px 10px", fontSize: 12 }}>
                <button onClick={() => aplicarVista(v)} style={{ border: "none", background: "none", cursor: "pointer", font: "inherit" }}>{v.nombre}{v.compartida && " ·compartida"}</button>
                {v.mia && <button onClick={() => borrarVista(v)} aria-label={`Eliminar vista ${v.nombre}`} style={{ border: "none", background: "none", cursor: "pointer", color: "var(--muted)" }}>✕</button>}
              </span>
            ))}
          </div>
        )}

        {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
        {dto && def.avisos && def.avisos(dto).length > 0 && (
          <div role="note" style={{ borderLeft: "3px solid var(--warn)", background: "var(--surface)", padding: "8px 12px", marginBottom: 12, borderRadius: 6 }}>
            {def.avisos(dto).map((a) => <p key={a} style={{ margin: "2px 0", fontSize: 13 }}>{a}</p>)}
          </div>
        )}
        {subtitulo && filas && <p className="muted" style={{ marginTop: 0 }}>{subtitulo}</p>}

        {filas && (
          <>
            <div style={{ display: "flex", justifyContent: "flex-end", gap: 8, marginBottom: 10, flexWrap: "wrap" }}>
              <button className="btn small secondary" onClick={() => exportarCsv(def.clave, columnas, filas)} disabled={filas.length === 0}>CSV</button>
              <button className="btn small secondary" onClick={hacerPdf} disabled={filas.length === 0}>PDF</button>
              <button className="btn small secondary" onClick={() => { setEmailForm({ email: "", asunto: def.etiqueta, cuerpo: "" }); setEnviar(true); }} disabled={filas.length === 0}>Enviar por correo</button>
              <button className="btn small" onClick={() => { setVistaForm({ nombre: "", compartir: false }); setGuardarVista(true); }}>Guardar vista</button>
            </div>
            <ReportGrid columnas={columnas} filas={filas} mostrarTotales={def.totales !== false} />
          </>
        )}
      </main>

      {guardarVista && (
        <Modal titulo="Guardar vista" onGuardar={hacerGuardarVista} onCerrar={() => setGuardarVista(false)} textoGuardar="Guardar">
          <label htmlFor="vi_nom">Nombre</label>
          <input id="vi_nom" value={vistaForm.nombre} onChange={(e) => setVistaForm({ ...vistaForm, nombre: e.target.value })} />
          <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 10 }}>
            <input type="checkbox" checked={vistaForm.compartir} onChange={(e) => setVistaForm({ ...vistaForm, compartir: e.target.checked })} /> Compartir con toda la empresa
          </label>
        </Modal>
      )}

      {presentacion && def.fichero?.aeat && (
        <Modal titulo={`Fichero AEAT del modelo ${def.fichero.aeat}`} onGuardar={hacerFicheroAeat} onCerrar={() => setPresentacion(null)} textoGuardar="Descargar">
          <label htmlFor="ae_just">Nº de justificante</label>
          <input id="ae_just" className="mono" inputMode="numeric" maxLength={13} value={presentacion.justificante}
            onChange={(e) => setPresentacion({ ...presentacion, justificante: e.target.value })} />
          <label htmlFor="ae_sust">Sustituye a la declaración nº</label>
          <input id="ae_sust" className="mono" inputMode="numeric" maxLength={13} value={presentacion.sustituye}
            onChange={(e) => setPresentacion({ ...presentacion, sustituye: e.target.value })} />
          <label htmlFor="ae_cont">Persona de contacto</label>
          <input id="ae_cont" value={presentacion.contacto}
            onChange={(e) => setPresentacion({ ...presentacion, contacto: e.target.value })} />
          <p style={{ fontSize: 12.5, marginBottom: 0 }}>Sin nº de justificante se usa {def.fichero.aeat}{filtros.anio}{def.filtro === "trimestre" ? filtros.trimestre.padStart(2, "0") : "00"}0001; en una sustitutiva, el siguiente al sustituido. Valida el fichero en el servicio de predeclaración de la AEAT antes de presentarlo.</p>
        </Modal>
      )}

      {enviar && (
        <Modal titulo="Enviar informe por correo" onGuardar={hacerEnviar} onCerrar={() => setEnviar(false)} textoGuardar="Enviar">
          <label htmlFor="em_to">Correo destinatario</label>
          <input id="em_to" type="email" value={emailForm.email} onChange={(e) => setEmailForm({ ...emailForm, email: e.target.value })} />
          <label htmlFor="em_as">Asunto</label>
          <input id="em_as" value={emailForm.asunto} onChange={(e) => setEmailForm({ ...emailForm, asunto: e.target.value })} />
          <label htmlFor="em_cu">Mensaje</label>
          <textarea id="em_cu" rows={4} value={emailForm.cuerpo} onChange={(e) => setEmailForm({ ...emailForm, cuerpo: e.target.value })} style={{ width: "100%", resize: "vertical" }} />
        </Modal>
      )}
    </div>
  );
}

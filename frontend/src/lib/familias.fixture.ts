import type { Familia, ValoresFamilia } from "./familias";

export const SIN_VALORES: ValoresFamilia = {
  codigoIva: null, codigoIvaCompra: null, proveedorHabitualId: null, margenObjetivo: null, prefijoArticulos: null, clase: null, unidad: null, controlarStock: null,
  seguimiento: null, vidaUtilDias: null, diasMinimosVida: null, salidaLotes: null, seVende: null, seCompra: null, codigoIntrastat: null, paisOrigen: null,
  comisionVenta: null,
};

/** Una familia como la da la API, con lo que se indique; `efectivos` se completa con lo suyo. */
export function familiaDePrueba(datos: Partial<Familia> & { id: string; nombre: string }): Familia {
  const f: Familia = {
    codigo: null, padreId: null, activo: true, rutaCompleta: datos.nombre, nivel: 0, efectivos: SIN_VALORES, observaciones: null, codigoIvaDefecto: null, codigoIvaCompraDefecto: null,
    proveedorHabitualId: null, margenObjetivo: null, prefijoArticulos: null, clase: null, unidad: null, controlarStock: null, seguimiento: null, vidaUtilDias: null, diasMinimosVida: null, salidaLotes: null,
    seVende: null, seCompra: null,
    codigoIntrastat: null, paisOrigen: null, comisionVenta: null, articulos: 0, ...datos,
  };
  const { codigoIvaDefecto: codigoIva, codigoIvaCompraDefecto: codigoIvaCompra, proveedorHabitualId, margenObjetivo, prefijoArticulos, clase, unidad, controlarStock, seguimiento, vidaUtilDias, diasMinimosVida, salidaLotes,
    seVende, seCompra, codigoIntrastat, paisOrigen, comisionVenta } = f;
  const suyos = { codigoIva, codigoIvaCompra, proveedorHabitualId, margenObjetivo, prefijoArticulos, clase, unidad, controlarStock, seguimiento, vidaUtilDias, diasMinimosVida, salidaLotes,
    seVende, seCompra, codigoIntrastat, paisOrigen, comisionVenta };
  return { ...f, efectivos: datos.efectivos ?? suyos };
}

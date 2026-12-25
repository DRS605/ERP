import { describe, expect, it } from "vitest";
import {
  cabeceraDelProveedor, cantidadQueSirve, comoSirve, conArticulo, conLeido, conPropuesta, conUnidad, cuerpoCompraNueva, cuerpoDeCompra, cuerpoLinea, eurLinea, faltaEnCompra, filtrosCompraApi, filtrosDeCompra,
  formularioCompraVacio, formularioDeCompra, importeLinea, ivaDeLineaCompra, leerDescuento, lineaDePedido, lineasCompraEnOtraMoneda, lineaVacia, situacionDeCompra, textoDescuento, totalesDeCompra,
  type LineaForm, type ParaPedidoCompra, type ProductoCompra, type PropuestaCompra,
} from "./pedidosCompra";
import { NINGUNO } from "./cabeceraVenta";
import { lineaCompra, pedidoCompra } from "./pedidosCompra.fixture";
import type { TipoIvaEmpresa } from "./regimenIva";
import { numeroDeTexto } from "./tabla";
import type { ArticuloLeido } from "./codigosBarras";

const PAPEL: ProductoCompra = { id: "p1", referencia: "PAP", nombre: "Papel A4", precioCompra: 4, unidad: "paquete", unidadCompra: "caja", factorCompra: 5, unidades: [{ unidad: "caja", factor: 5 }] };
const TARIFA: PropuestaCompra = {
  referencia: "PA-80", unidad: "caja", factor: 5, precio: 18, descuento: 10, descuento2: 5, precioNeto: 15.39, origen: "Proveedor", divisa: null, faltaCambio: false, precioDesde: "2026-01-01", tramoDesde: 0,
  unidadPedido: "caja", cantidadMinima: 0, multiplo: 0, plazoEntregaDias: 4,
};
const linea = (campos: Partial<LineaForm>): LineaForm => ({ ...lineaVacia(), ...campos });

describe("líneas de un pedido de compra", () => {
  it("lee uno o dos descuentos y los vuelve a escribir igual", () => {
    expect(leerDescuento("")).toEqual([0, 0]);
    expect(leerDescuento("7,5 %")).toEqual([7.5, 0]);
    expect(leerDescuento("40 + 5")).toEqual([40, 5]);
    for (const mal of ["40+", "a", "101", "-1", "1+2+3"]) expect(leerDescuento(mal)).toBeNull();
    expect(textoDescuento(40, 5)).toBe("40+5");
    expect(textoDescuento(7.5, 0)).toBe("7,5");
    expect(textoDescuento(0, 5)).toBe("0+5");
    expect(textoDescuento(0, 0)).toBe("");
  });

  it("encadena los descuentos en el importe y guarda los decimales de un precio por miles", () => {
    expect(importeLinea(linea({ cantidad: "10", precioUnitario: "20", descuento: "40+5" }))).toBe(114);
    expect(importeLinea(linea({ cantidad: "5000", precioUnitario: "0.01235" }))).toBe(61.75);
    expect(eurLinea(0.01235)).toBe("0,01235\u00a0€");
    expect(eurLinea(18)).toBe("18,00\u00a0€");
  });

  it("un cero con decimales no son miles", () => {
    expect(numeroDeTexto("0.125")).toBe(0.125);
    expect(numeroDeTexto("1.250")).toBe(1250);
  });

  it("al elegir el artículo entra lo de su ficha y después lo del proveedor", () => {
    const l = conArticulo(linea({ cantidad: "4" }), PAPEL);
    expect([l.unidad, l.precioUnitario, l.descripcion]).toEqual(["caja", "20", "Papel A4"]);
    const p = conPropuesta(l, TARIFA);
    expect([p.unidad, p.precioUnitario, p.descuento, p.referencia]).toEqual(["caja", "18", "10+5", "PA-80"]);
    expect(conArticulo(p, undefined)).toMatchObject({ productoId: "", unidad: "", referencia: "", descuento: "", propuesta: null });
  });

  it("lo escrito a mano no lo cambia la propuesta", () => {
    const l = linea({ productoId: "p1", unidad: "paquete", precioUnitario: "3", descuento: "", referencia: "MIA", aMano: { precio: true, unidad: true, referencia: true } });
    expect(conPropuesta(l, TARIFA)).toMatchObject({ unidad: "paquete", precioUnitario: "3", descuento: "", referencia: "MIA" });
  });

  it("al cambiar de unidad el precio pasa a la nueva", () => {
    expect(conUnidad(linea({ productoId: "p1", unidad: "caja", precioUnitario: "20" }), "paquete", PAPEL)).toMatchObject({ unidad: "paquete", precioUnitario: "4", aMano: { unidad: true } });
  });

  it("dice lo que sirve el proveedor cuando se pide menos o fuera de sus múltiplos", () => {
    const pide = (cantidad: string, unidad: string, mas: Partial<PropuestaCompra>) => cantidadQueSirve(linea({ cantidad, unidad, propuesta: { ...TARIFA, ...mas } }), PAPEL);
    expect(pide("3", "caja", {})).toBeNull();
    expect(pide("3", "caja", { cantidadMinima: 10 })).toEqual({ cantidad: 10, unidad: "caja" });
    expect(pide("12", "paquete", { multiplo: 1 })).toEqual({ cantidad: 3, unidad: "caja" });
    expect(pide("15", "paquete", { multiplo: 1 })).toBeNull();
    expect(pide("7", "caja", { cantidadMinima: 3, multiplo: 5 })).toEqual({ cantidad: 10, unidad: "caja" });
    expect(comoSirve({ ...TARIFA, cantidadMinima: 10, multiplo: 5 })).toBe("Sirve un mínimo de 10 cajas, de 5 en 5");
    expect(comoSirve({ ...TARIFA, multiplo: 5 })).toBe("Sirve cajas de 5 en 5");
    expect(comoSirve({ ...TARIFA, multiplo: 1 })).toBe("Sirve cajas sin partir");
  });

  it("lo que aún se pregunta lo pone el servidor; lo demás viaja como se ve", () => {
    const l = conPropuesta(conArticulo(linea({ cantidad: "4" }), PAPEL), TARIFA);
    expect(cuerpoLinea(l, 1)).toEqual({ productoId: "p1", descripcion: "Papel A4", cantidad: 4, unidad: "caja", precioUnitario: 18, descuento: 10, descuento2: 5, referenciaProveedor: "PA-80", codigoIva: null, almacenId: null, fechaPrevista: null });
    expect(cuerpoLinea({ ...l, leyendo: true }, 1)).toMatchObject({ unidad: null, precioUnitario: null, descuento: null, descuento2: null, referenciaProveedor: null });
    expect(cuerpoLinea({ ...l, leyendo: true, aMano: { precio: true } }, 1)).toMatchObject({ precioUnitario: 18, descuento: 10 });
    expect(cuerpoLinea(linea({ descripcion: "Portes" }), 1)).toMatchObject({ productoId: null, precioUnitario: 0, unidad: null });
    expect(() => cuerpoLinea({ ...l, descuento: "x" }, 2)).toThrow("Línea 2: «x» no es un descuento");
  });

  it("el lector suma a la línea del artículo en esa unidad o llena la primera vacía", () => {
    const leido = { producto: { ...PAPEL, precioCompra: 4 }, unidad: "caja", factor: 5, cantidad: 5 } as unknown as ArticuloLeido;
    const una = conLeido([lineaVacia()], leido);
    expect(una).toHaveLength(1);
    expect(una[0]).toMatchObject({ productoId: "p1", cantidad: "1", unidad: "caja", precioUnitario: "20" });
    expect(conLeido(una, leido)[0].cantidad).toBe("2");
  });
});

describe("impuestos y totales de un pedido de compra", () => {
  const impuestos = [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, recargoEquivalencia: 1.4 }, { codigo: "INTRA", nombre: "Intracomunitaria", porcentaje: 0 }];
  const tipos = [{ codigo: "INTRA", nombre: "Intracomunitaria", porcentaje: 0, clase: "Intracomunitario", activo: true }] as unknown as TipoIvaEmpresa[];
  const con = (proveedor: { regimenIva: "General" | "Intracomunitario"; codigoIvaDefecto: string | null } | null) => ({ proveedor, tipos, impuestos });

  it("el IVA de la línea manda; después el régimen del proveedor, el artículo, lo habitual en el proveedor y el general", () => {
    const [l, papel] = [linea({}), { ...PAPEL, codigoIvaCompra: "IVA10" }];
    expect(ivaDeLineaCompra(linea({ codigoIva: "IVA21" }), papel, con({ regimenIva: "Intracomunitario", codigoIvaDefecto: null }))).toBe("IVA21");
    expect(ivaDeLineaCompra(l, papel, con({ regimenIva: "Intracomunitario", codigoIvaDefecto: null }))).toBe("INTRA");
    expect(ivaDeLineaCompra(l, papel, con({ regimenIva: "General", codigoIvaDefecto: "IVA21" }))).toBe("IVA10");
    expect(ivaDeLineaCompra(l, null, con({ regimenIva: "General", codigoIvaDefecto: "IVA10" }))).toBe("IVA10");
    expect(ivaDeLineaCompra(l, null, con(null))).toBe("IVA21");
  });

  it("la cuota de cada tipo sale de su base redondeada; el recargo, solo si la empresa está en él", () => {
    const lineas = [{ codigoIva: "IVA10", importe: 0.35 }, { codigoIva: "IVA21", importe: 10.02 }, { codigoIva: "IVA21", importe: 0.03 }];
    const t = totalesDeCompra(lineas, impuestos, false);
    expect(t.desglose.map((d) => [d.codigoIva, d.base, d.cuota, d.recargo])).toEqual([["IVA21", 10.05, 2.11, 0], ["IVA10", 0.35, 0.04, 0]]);
    expect([t.base, t.iva, t.recargo, t.total]).toEqual([10.4, 2.15, 0, 12.55]);
    expect(totalesDeCompra(lineas, impuestos, true)).toMatchObject({ recargo: 0.52, total: 13.07 });
  });

  it("de una línea con el pendiente cerrado solo suma lo que se espera", () => {
    expect(importeLinea(lineaDePedido(lineaCompra("l1", "Cajas", { cantidad: 10, cantidadAnulada: 4, precioUnitario: 2 })))).toBe(12);
  });
});

describe("cabecera, filtros y estados de un pedido de compra", () => {
  it("lo que se quita de lo habitual en el proveedor viaja vacío, y no sin decir", () => {
    const para = { propuesta: { incoterm: "EXW", portes: "Debidos", transportista: { id: "t1", nombre: "T" }, observaciones: "Palets", comprador: { id: "u1", nombre: "Ana" } }, abiertos: [], aviso: null } as unknown as ParaPedidoCompra;
    const f = { ...formularioCompraVacio(), ...cabeceraDelProveedor(para) };
    expect(cuerpoCompraNueva(f)).toMatchObject({ incoterm: "EXW", portes: "Debidos", transportistaId: "t1", observaciones: "Palets", compradorId: "u1" });
    expect(cuerpoCompraNueva({ ...f, incoterm: "", transportistaId: "", observaciones: " ", compradorId: "" })).toMatchObject({ incoterm: "", transportistaId: NINGUNO, observaciones: "", compradorId: NINGUNO });
  });

  it("un pedido guardado vuelve a viajar igual, con el identificador de cada línea", () => {
    const p = pedidoCompra({ referencia: "OF-1", divisa: "USD", cambio: 0.8, cambioPactado: true, almacenId: "a1", lineas: [lineaCompra("l1", "Cajas", { descuento: 40, descuento2: 5, almacenId: "a2", fechaPrevista: "2026-12-20" })] });
    expect(cuerpoDeCompra(formularioDeCompra(p))).toMatchObject({
      fecha: "2026-12-10", referencia: "OF-1", divisa: "USD", cambio: 0.8, almacenId: "a1", transportistaId: null,
      lineas: [{ id: "l1", cantidad: 10, precioUnitario: 12.1, descuento: 40, descuento2: 5, codigoIva: "IVA21", almacenId: "a2", fechaPrevista: "2026-12-20" }],
    });
  });

  it("al cambiar de moneda se convierte lo puesto a mano; lo del proveedor se vuelve a pedir", () => {
    const [mano, suya, libre] = lineasCompraEnOtraMoneda([
      linea({ productoId: "p1", precioUnitario: "10", aMano: { precio: true } }), linea({ productoId: "p1", precioUnitario: "10" }), linea({ descripcion: "Portes", precioUnitario: "10" }),
    ], 1.25);
    expect([mano.precioUnitario, suya.precioUnitario, libre.precioUnitario]).toEqual(["12.5", "10", "12.5"]);
  });

  it("dice qué falta para guardarlo", () => {
    expect(faltaEnCompra([])).toBe("El pedido no tiene líneas.");
    expect(faltaEnCompra([linea({ descripcion: "Cajas" }), linea({})])).toBe("Línea 2: indica la descripción.");
    expect(faltaEnCompra([linea({ descripcion: "Cajas", cantidad: "0" })])).toBe("Línea 1: indica la cantidad de «Cajas».");
    expect(faltaEnCompra([linea({ descripcion: "Cajas" })])).toBe("");
  });

  it("los filtros vienen de la dirección y van a la API con sus nombres", () => {
    const f = filtrosDeCompra(new URLSearchParams("estado=facturar&proveedorId=pr1&desde=2026-01-01"));
    expect(filtrosCompraApi(f)).toMatchObject({ pendientes: "DeFacturar", proveedorId: "pr1", desde: "2026-01-01" });
    expect(filtrosCompraApi(filtrosDeCompra(new URLSearchParams("estado=Borrador")))).toMatchObject({ estado: "Borrador" });
    expect(filtrosDeCompra(new URLSearchParams("estado=raro")).estado).toBe("");
    expect(situacionDeCompra({ situacion: "RecibidoParcial" })).toMatchObject({ nombre: "Recibido en parte", clase: "warn" });
    expect(situacionDeCompra({ estado: "Otro" })).toEqual({ nombre: "Otro", clase: "" });
  });
});

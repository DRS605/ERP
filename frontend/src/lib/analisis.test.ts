import { describe, expect, it } from "vitest";
import {
  abreviado, coherente, condicionEscrita, conSigno, consultaPara, datosGrafico, disenoDe, disenoNuevo, escribir, escribirCifra, fechasDe, fichaDe, filasDeTabla, filasVisibles, filtrando, filtroEscrito, filtrosDeFila,
  igualDiseno, leerDiseno, marcasDeEje, nombresCortos, periodoEscrito, variacion, type Datos, type FilaResultado, type Resultado, type Valor,
} from "./analisis";

const datos: Datos = {
  clave: "ventas", nombre: "Ventas", area: "ventas",
  fechas: [{ clave: "factura", nombre: "Fecha de factura", prevista: false }, { clave: "entrega", nombre: "Entrega prevista", prevista: true }],
  dimensiones: [
    { clave: "cliente", nombre: "Cliente", grupo: "Cliente", esFecha: false, conCodigo: true, conTexto: true },
    { clave: "comercial", nombre: "Comercial", grupo: "Cliente", esFecha: false, conCodigo: true, conTexto: true },
    { clave: "mes", nombre: "Mes", grupo: "Fecha", esFecha: true, conCodigo: false, conTexto: false },
  ],
  medidas: [
    { clave: "base", nombre: "Base imponible", grupo: "Importes", formato: "Importe", aditiva: true },
    { clave: "margen_pct", nombre: "Margen %", grupo: "Resultado", formato: "Porcentaje", aditiva: false },
    { clave: "facturas", nombre: "Facturas", grupo: "Recuentos", formato: "Entero", aditiva: false },
  ],
};
const nuevo = disenoNuevo(datos);
const valor = (nombre: string, clave: string | null = nombre): Valor => ({ clave, codigo: null, nombre });
const fila = (nivel: number, v: Valor, medidas: (number | null)[], mas: Partial<FilaResultado> = {}): FilaResultado =>
  ({ nivel, valor: v, medidas, anteriores: null, celdas: null, participacion: null, acumulado: null, clase: null, esResto: false, ...mas });
const resultado = (dims: string[], filas: FilaResultado[], mas: Partial<Resultado> = {}): Resultado => ({
  datos: "ventas", titulo: "Ventas", fecha: { clave: "factura", nombre: "Fecha de factura" }, desde: "2026-01-01", hasta: "2026-12-24", desdeAnterior: null, hastaAnterior: null,
  dimensiones: dims.map((c) => datos.dimensiones.find((d) => d.clave === c)!), medidas: [datos.medidas[0]], columna: null, columnas: [], filas, filtros: [], grupos: filas.filter((f) => f.nivel === 1).length, incompleto: false, ...mas,
});
const normal = (t: string) => t.replace(/\u00a0/g, " ");

describe("Periodos del análisis", () => {
  const de = (periodo: Parameters<typeof fechasDe>[0]["periodo"], hoy = "2026-08-15", prevista = false) => Object.values(fechasDe({ periodo, desde: "2026-02-03", hasta: "" }, prevista, hoy)).join(" a ");
  it("los que están en curso acaban hoy y los anteriores van enteros", () => {
    expect(de("mes")).toBe("2026-08-01 a 2026-08-15");
    expect(de("trimestre")).toBe("2026-07-01 a 2026-08-15");
    expect(de("anio")).toBe("2026-01-01 a 2026-08-15");
    expect(de("mes_anterior")).toBe("2026-07-01 a 2026-07-31");
    expect(de("trimestre_anterior")).toBe("2026-04-01 a 2026-06-30");
    expect(de("trimestre_anterior", "2026-02-10")).toBe("2025-10-01 a 2025-12-31");
    expect(de("anio_anterior")).toBe("2025-01-01 a 2025-12-31");
    expect(de("treinta_dias")).toBe("2026-07-17 a 2026-08-15");
    expect(de("doce_meses")).toBe("2025-09-01 a 2026-08-15");
  });
  it("con una fecha prevista, el periodo en curso llega hasta su final", () => {
    expect(de("mes", "2026-08-15", true)).toBe("2026-08-01 a 2026-08-31");
    expect(de("trimestre", "2026-08-15", true)).toBe("2026-07-01 a 2026-09-30");
    expect(de("anio", "2026-08-15", true)).toBe("2026-01-01 a 2026-12-31");
    expect(de("proximos_treinta")).toBe("2026-08-15 a 2026-09-13");
  });
  it("el personalizado lleva las suyas y puede quedar abierto", () => {
    expect(fechasDe({ periodo: "fechas", desde: "2026-02-03", hasta: "" })).toEqual({ desde: "2026-02-03", hasta: null });
    expect(fechasDe({ periodo: "todo", desde: "2026-02-03", hasta: "" })).toEqual({ desde: null, hasta: null });
    expect(periodoEscrito("2026-02-03", null)).toBe("Desde 03/02/2026");
    expect(periodoEscrito(null, null)).toBe("Todas las fechas");
  });
});

describe("Diseño del análisis", () => {
  it("el de un predefinido, y lo que se pide con él", () => {
    const d = disenoDe({ clave: "x", nombre: "X", periodo: "doce_meses", consulta: { datos: "ventas", filas: ["cliente"], medidas: ["base"], comparar: "AnioAnterior", filtros: [{ dimension: "comercial", operador: "SinValor", valores: null as unknown as string[] }] } });
    expect(d).toMatchObject({ periodo: "doce_meses", comparar: "AnioAnterior", columna: "", limite: null, grafico: true, filtros: [{ dimension: "comercial", operador: "SinValor", valores: [] }] });
    const c = consultaPara(d, datos);
    expect(c).toMatchObject({ datos: "ventas", filas: ["cliente"], columna: null, fecha: null, orden: null });
    expect(c.desde).not.toBeNull();
  });
  it("uno guardado pierde lo que ya no existe", () => {
    const leido = leerDiseno(JSON.stringify({ datos: "ventas", filas: ["cliente", "planeta"], medidas: ["inventada"], columna: "otra", fecha: "nunca", periodo: "siglo", filtros: [{ dimension: "planeta", operador: "Igual", valores: ["x"] }], orden: "inventada" }), [datos])!;
    expect(leido).toMatchObject({ filas: ["cliente"], medidas: ["base"], columna: "", fecha: "", periodo: "anio", filtros: [], orden: "" });
    expect(leerDiseno("{", [datos])).toBeNull();
    expect(leerDiseno('{"datos":"compras"}', [datos])).toBeNull();
  });
  it("lo que deja de tener sentido se quita solo", () => {
    expect(coherente({ ...nuevo, periodo: "todo", comparar: "AnioAnterior", orden: "base", ordenSobre: "Diferencia" })).toMatchObject({ comparar: "Ninguna", ordenSobre: "Actual" });
    expect(coherente({ ...nuevo, orden: "margen_pct", ascendente: true })).toMatchObject({ orden: "", ascendente: false });
    expect(coherente({ ...nuevo, filas: ["mes"], columna: "mes" }).columna).toBe("");
    expect(consultaPara({ ...nuevo, filas: [], limite: 5, condiciones: [{ medida: "base", operador: "MayorQue", valor: 1 }] })).toMatchObject({ limite: null, condiciones: [] });
  });
  it("las fechas solo cuentan como cambio si el periodo es personalizado", () => {
    expect(igualDiseno(nuevo, { ...nuevo, desde: "2026-01-01" })).toBe(true);
    expect(igualDiseno({ ...nuevo, periodo: "fechas" }, { ...nuevo, periodo: "fechas", desde: "2026-01-01" })).toBe(false);
    expect(igualDiseno(nuevo, { ...nuevo, participacion: true })).toBe(false);
  });
  it("filtrar por un valor sustituye al filtro de esa dimensión; excluir se va sumando", () => {
    const uno = filtrando({ ...nuevo, filtros: [{ dimension: "cliente", operador: "Contiene", valores: ["bar"] }] }, "cliente", valor("Bar", "c1"), false);
    expect(uno.filtros).toEqual([{ dimension: "cliente", operador: "Igual", valores: ["c1"] }]);
    const sin = filtrando(filtrando(nuevo, "comercial", valor("Sin comercial", null), true), "comercial", valor("Ana", "a"), true);
    expect(sin.filtros).toEqual([{ dimension: "comercial", operador: "Distinto", valores: ["", "a"] }]);
    expect(filtrando(nuevo, "cliente", valor("Bar", "c1"), true).filtros).toEqual([{ dimension: "cliente", operador: "Distinto", valores: ["c1"] }]);
  });
});

describe("Cifras del análisis", () => {
  it("se escriben según su formato", () => {
    expect(normal(escribir(1234.5, "Importe"))).toBe("1.234,50 €");
    expect(escribirCifra(1234.5, "Importe")).toBe("1.234,50");
    expect(normal(escribirCifra(14.1, "Porcentaje"))).toBe("14,10 %");
    expect(escribir(3000, "Cantidad")).toBe("3.000");
    expect(escribir(-12.3456, "Cantidad")).toBe("−12,346");
    expect(escribir(-0.0001, "Cantidad")).toBe("0");
    expect(escribir(3, "Entero")).toBe("3");
    expect(escribir("2026-03-01", "Fecha")).toBe("01/03/2026");
    expect(escribir(null, "Importe")).toBe("");
    expect(conSigno("5", 5) + conSigno("−5", -5) + conSigno("0", 0)).toBe("+5−50");
  });
  it("la variación: lo que se suma y falta es cero, un porcentaje solo en puntos y de un negativo sobre su valor", () => {
    const [importe, porcentaje, recuento] = datos.medidas;
    expect(variacion(150, 100, importe)).toEqual({ diferencia: 50, porcentaje: 50 });
    expect(variacion(150, null, importe)).toEqual({ diferencia: 150, porcentaje: null });
    expect(variacion(null, 100, importe)).toEqual({ diferencia: -100, porcentaje: -100 });
    expect(variacion(100, -50, importe)).toEqual({ diferencia: 150, porcentaje: 300 });
    expect(variacion(null, null, importe)).toEqual({ diferencia: null, porcentaje: null });
    expect(variacion(30, 20, porcentaje)).toEqual({ diferencia: 10, porcentaje: null });
    expect(variacion(30, null, porcentaje)).toEqual({ diferencia: null, porcentaje: null });
    expect(variacion(3, null, recuento)).toEqual({ diferencia: 3, porcentaje: null });
    expect(variacion(0.3, 0.1, importe).diferencia).toBe(0.2);
  });
  it("filtros y condiciones se leen enteros", () => {
    expect(filtroEscrito({ nombre: "Cliente", operador: "Igual", valores: ["A", "B", "C", "D", "E"].map((x) => valor(x)) })).toBe("Cliente: A, B, C y 2 más");
    expect(filtroEscrito({ nombre: "País", operador: "Distinto", valores: [valor("Portugal")] })).toBe("País distinto de: Portugal");
    expect(filtroEscrito({ nombre: "Zona", operador: "SinValor", valores: [] })).toBe("Zona: sin valor");
    expect(normal(condicionEscrita({ medida: "base", operador: "Entre", valor: 10, hasta: 20 }, datos.medidas[0]))).toBe("Base imponible entre 10,00 € y 20,00 €");
    expect(normal(condicionEscrita({ medida: "base", operador: "MayorQue", valor: 1000 }, datos.medidas[0]))).toBe("Base imponible mayor que 1.000,00 €");
  });
  it("solo tiene ficha un valor de un maestro", () => {
    const id = "0190f3a2-1b2c-7d3e-8f40-123456789abc";
    expect(fichaDe("cliente", id)).toBe(`/clientes/${id}`);
    expect(fichaDe("cliente", "Cliente de contado")).toBeNull();
    expect(fichaDe("comercial", null)).toBeNull();
    expect(fichaDe("mes", "2026-01")).toBeNull();
  });
});

describe("Filas y gráfico del análisis", () => {
  const r = resultado(["comercial", "cliente"], [
    fila(0, valor("Total"), [100]), fila(1, valor("Ana", "a"), [70]), fila(2, valor("Bar", "c1"), [50]), fila(2, valor("Hotel", "c2"), [20]),
    fila(1, valor("Sin comercial", null), [30]), fila(2, valor("Bar", "c1"), [30]), fila(1, valor("Otros"), [0], { esResto: true }),
  ]);
  it("cada fila lleva su camino, que filtra sus registros", () => {
    const filas = filasDeTabla(r);
    expect(filas.map((f) => f.camino.map((v) => v.nombre).join("/"))).toEqual(["Ana", "Ana/Bar", "Ana/Hotel", "Sin comercial", "Sin comercial/Bar", "Otros"]);
    expect(new Set(filas.map((f) => f.id)).size).toBe(6);
    expect(filas.map((f) => f.conHijos)).toEqual([true, false, false, true, false, false]);
    expect(filtrosDeFila(filas[4].camino, r.dimensiones)).toEqual([{ dimension: "comercial", operador: "Igual", valores: [""] }, { dimension: "cliente", operador: "Igual", valores: ["c1"] }]);
    expect(filasVisibles(filas, (f) => f.fila.valor.nombre === "Ana").map((f) => f.fila.valor.nombre)).toEqual(["Ana", "Sin comercial", "Bar", "Otros"]);
  });
  it("dibuja los mayores grupos, sin el resto", () => {
    const g = datosGrafico(r, 0, false)!;
    expect(g).toMatchObject({ tipo: "barras", por: "Comercial", comparado: false, deCuantos: 2 });
    expect(g.puntos.map((p) => p.valor)).toEqual([70, 30]);
    const muchos = datosGrafico(resultado(["cliente"], [fila(0, valor("Total"), [0]), ...Array.from({ length: 15 }, (_, i) => fila(1, valor(`C${i}`), [i === 0 ? -90 : i]))]), 0, false)!;
    expect(muchos.puntos).toHaveLength(10);
    expect(muchos.puntos[9]).toMatchObject({ nombre: "C0", valor: -90 });
    expect(datosGrafico(resultado(["cliente"], [fila(0, valor("Total"), [1]), fila(1, valor("A"), [1])]), 0, false)).toBeNull();
  });
  it("una fecha se dibuja en su orden, y el anterior solo si lo hubo", () => {
    const meses = [fila(0, valor("Total"), [3], { anteriores: [5] }), fila(1, valor("Marzo 2026", "2026-03"), [2], { anteriores: [5] }), fila(1, valor("Enero 2026", "2026-01"), [1])];
    const g = datosGrafico(resultado(["mes"], meses, { desdeAnterior: "2025-01-01" }), 0, false)!;
    expect(g).toMatchObject({ tipo: "serie", comparado: true });
    expect(g.puntos.map((p) => [p.corto, p.valor, p.anterior])).toEqual([["Ene.", 1, null], ["Mar.", 2, 5]]);
    const sinAntes = meses.map((f) => ({ ...f, anteriores: [0] }));
    expect(datosGrafico(resultado(["mes"], sinAntes, { desdeAnterior: "2025-01-01" }), 0, false)!.comparado).toBe(false);
  });
  it("ordenado por la diferencia, dibuja lo que ha subido y bajado", () => {
    const g = datosGrafico(resultado(["cliente"], [fila(0, valor("Total"), [0], { anteriores: [0] }), fila(1, valor("A"), [10], { anteriores: [100] }), fila(1, valor("B"), [60], { anteriores: [20] })], { desdeAnterior: "2025-01-01" }), 0, true)!;
    expect(g.tipo).toBe("variacion");
    expect(g.puntos.map((p) => p.nombre)).toEqual(["B", "A"]);
  });
  it("con fechas en columnas, el total de cada una", () => {
    const g = datosGrafico(resultado(["cliente"], [fila(0, valor("Total"), [5], { celdas: [[2], [null], [3]] })], { columna: datos.dimensiones[2], columnas: [valor("Diciembre 2025", "2025-12"), valor("Enero 2026", "2026-01"), valor("Febrero 2026", "2026-02")] }), 0, false)!;
    expect(g.puntos.map((p) => [p.corto, p.valor])).toEqual([["Dic. 2025", 2], ["Ene. 2026", 0], ["Feb. 2026", 3]]);
  });
  it("los nombres cortos no repiten el año si es el mismo", () => {
    const mes = datos.dimensiones[2];
    expect(nombresCortos(mes, [valor("Mayo 2026"), valor("Semana 12 de 2026"), valor("1T de 2026")])).toEqual(["Mayo", "S12", "1T"]);
    expect(nombresCortos(mes, [valor("2025"), valor("2026")])).toEqual(["2025", "2026"]);
    expect(nombresCortos(datos.dimensiones[0], [valor("Septiembre 2026 SL")])).toEqual(["Septiembre 2026 SL"]);
  });
  it("el eje va de cero en cero, con valores redondos", () => {
    expect(marcasDeEje(0, 5183)).toEqual([0, 2000, 4000, 6000]);
    expect(marcasDeEje(-30, 70)).toEqual([-50, -25, 0, 25, 50, 75]);
    expect(marcasDeEje(0, 0)).toEqual([0]);
    expect(marcasDeEje(12, 0.3)).toContain(0);
    expect([abreviado(6000), abreviado(12500), abreviado(3200000), abreviado(-25), abreviado(0.5)]).toEqual(["6.000", "12,5 mil", "3,2 M", "−25", "0,5"]);
  });
});

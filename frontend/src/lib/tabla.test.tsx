import { describe, expect, it } from "vitest";
import {
  celdaCsv,
  comparar,
  csvDe,
  fechaDeFiltro,
  fechaIso,
  numeroDeTexto,
  ordenar,
  pruebaFiltro,
  recuento,
  textoDe,
  tipoDeColumna,
  valorDeTexto,
  type Valor,
} from "./tabla";

function Componente() {
  return <span>oculto</span>;
}

describe("textoDe", () => {
  it("junta el texto de los elementos HTML anidados y se salta los componentes", () => {
    expect(textoDe(<strong className="mono">F-2026/0001</strong>)).toBe("F-2026/0001");
    expect(
      textoDe(
        <span>
          {"1.200,00 €"}
          <span className="muted"> / 5.000,00 €</span>
          <Componente />
          {null}
          {false}
        </span>,
      ),
    ).toBe("1.200,00 € / 5.000,00 €");
    expect(textoDe(<>{["a", 1]}</>)).toBe("a1");
    expect(valorDeTexto(textoDe(<div><div>Abonos Sur</div><div className="mono">B12345678</div></div>), false)).toBe("Abonos Sur B12345678");
    expect(textoDe(undefined)).toBe("");
  });
});

describe("números y fechas escritos en español", () => {
  it("lee importes, porcentajes y miles", () => {
    expect(numeroDeTexto("1.234,56 €")).toBe(1234.56);
    expect(numeroDeTexto("-3,5 %")).toBe(-3.5);
    expect(numeroDeTexto("12")).toBe(12);
    expect(numeroDeTexto("1.000")).toBe(1000);
    expect(numeroDeTexto("2.5")).toBe(2.5);
    expect(numeroDeTexto("+7")).toBe(7);
    expect(numeroDeTexto("−1.250,00 €")).toBe(-1250);
    expect(numeroDeTexto("abc")).toBeNull();
    expect(numeroDeTexto("")).toBeNull();
  });

  it("pasa fechas a ISO", () => {
    expect(fechaIso("01/09/2026")).toBe("2026-09-01");
    expect(fechaIso("1/9/2026")).toBe("2026-09-01");
    expect(fechaIso("2026-09-01T10:00:00Z")).toBe("2026-09-01");
    expect(fechaIso("09/2026")).toBeNull();
  });

  it("da el valor de una celda: número en las numéricas, fecha si lo es, texto si no y vacío con la raya", () => {
    expect(valorDeTexto("1.272,00 €", true)).toBe(1272);
    expect(valorDeTexto("4 (1 dev.)", true)).toBe(4);
    expect(valorDeTexto("15/03/2026", false)).toBe("2026-03-15");
    expect(valorDeTexto("Emitida", false)).toBe("Emitida");
    expect(valorDeTexto("—", true)).toBeNull();
    expect(valorDeTexto("  ", false)).toBeNull();
  });
});

describe("orden", () => {
  it("ordena números, textos sin tildes ni mayúsculas y deja los vacíos al final en los dos sentidos", () => {
    const filas: Valor[] = [3, null, 10, 1];
    expect(ordenar(filas, (v) => v, "asc")).toEqual([1, 3, 10, null]);
    expect(ordenar(filas, (v) => v, "desc")).toEqual([10, 3, 1, null]);
    expect(ordenar(["Ñu", "avión", "Álamo", "zapato"], (v) => v, "asc")).toEqual(["Álamo", "avión", "Ñu", "zapato"]);
    expect(ordenar(["F-10", "F-9", "F-100"], (v) => v, "asc")).toEqual(["F-9", "F-10", "F-100"]);
  });

  it("respeta el orden de llegada entre iguales", () => {
    const filas = [
      { n: "b", v: 1 },
      { n: "a", v: 1 },
      { n: "c", v: 0 },
    ];
    expect(ordenar(filas, (f) => f.v, "asc").map((f) => f.n)).toEqual(["c", "b", "a"]);
    expect(comparar("", "x", "desc")).toBe(1);
  });
});

describe("filtros por columna", () => {
  const probar = (tipo: "texto" | "numero" | "fecha" | "opciones", filtro: string, valores: Valor[]) => {
    const prueba = pruebaFiltro(tipo, filtro);
    if (!prueba) throw new Error(`Filtro no válido: ${filtro}`);
    return valores.filter(prueba);
  };

  it("texto: contiene, sin tildes ni mayúsculas", () => {
    expect(probar("texto", "jose", ["José García", "Ana", null])).toEqual(["José García"]);
    expect(probar("texto", "  ", ["a", null])).toEqual(["a", null]);
  });

  it("números: igual, comparaciones, distinto y rangos", () => {
    const v = [0, 50, 100, 1500.5, null];
    expect(probar("numero", "100", v)).toEqual([100]);
    expect(probar("numero", "> 100", v)).toEqual([1500.5]);
    expect(probar("numero", ">=100", v)).toEqual([100, 1500.5]);
    expect(probar("numero", "< 50", v)).toEqual([0]);
    expect(probar("numero", "<= 50", v)).toEqual([0, 50]);
    expect(probar("numero", "<> 0", v)).toEqual([50, 100, 1500.5]);
    expect(probar("numero", "!= 0", v)).toEqual([50, 100, 1500.5]);
    expect(probar("numero", "50..100", v)).toEqual([50, 100]);
    expect(probar("numero", "100..", v)).toEqual([100, 1500.5]);
    expect(probar("numero", "..50", v)).toEqual([0, 50]);
    expect(probar("numero", "1.500,50", v)).toEqual([1500.5]);
  });

  it("fechas: día, mes, año, comparaciones y rangos", () => {
    const v = ["2026-02-28", "2026-03-01", "2026-03-15", "2026-04-02", "2025-12-31", null];
    expect(probar("fecha", "15/03/2026", v)).toEqual(["2026-03-15"]);
    expect(probar("fecha", "03/2026", v)).toEqual(["2026-03-01", "2026-03-15"]);
    expect(probar("fecha", "2025", v)).toEqual(["2025-12-31"]);
    expect(probar("fecha", "> 03/2026", v)).toEqual(["2026-04-02"]);
    expect(probar("fecha", ">= 01/03/2026", v)).toEqual(["2026-03-01", "2026-03-15", "2026-04-02"]);
    expect(probar("fecha", "01/03/2026..31/03/2026", v)).toEqual(["2026-03-01", "2026-03-15"]);
    expect(probar("fecha", "1/3/26", v)).toEqual(["2026-03-01"]);
    expect(fechaDeFiltro("2026-03")).toBe("2026-03");
  });

  it("opciones: igual al valor elegido", () => {
    expect(probar("opciones", "Emitida", ["Emitida", "Cobrada", "Emitida"])).toEqual(["Emitida", "Emitida"]);
  });

  it("lo que no se entiende no filtra: se marca como no válido", () => {
    expect(pruebaFiltro("numero", "mucho")).toBeNull();
    expect(pruebaFiltro("numero", "> ")).toBeNull();
    expect(pruebaFiltro("numero", "..")).toBeNull();
    expect(pruebaFiltro("fecha", "ayer")).toBeNull();
    expect(pruebaFiltro("fecha", "31/02..x")).toBeNull();
  });

  it("deduce el tipo de la columna", () => {
    expect(tipoDeColumna(true, ["x"])).toBe("numero");
    expect(tipoDeColumna(false, ["2026-01-01", null])).toBe("fecha");
    expect(tipoDeColumna(false, ["2026-01-01", "Ana"])).toBe("texto");
    expect(tipoDeColumna(undefined, [null])).toBe("texto");
  });
});

describe("exportación y recuento", () => {
  it("CSV para Excel en español: «;», coma decimal, fechas dd/mm/aaaa y comillas", () => {
    expect(celdaCsv(1234.5)).toBe("1234,5");
    expect(celdaCsv("2026-03-15")).toBe("15/03/2026");
    expect(celdaCsv('Uva "Red Globe"; caja')).toBe('"Uva ""Red Globe""; caja"');
    expect(celdaCsv(null)).toBe("");
    expect(csvDe(["Cliente", "Total"], [["Ana", 10], ["Luis", 0.1 + 0.2]])).toBe("Cliente;Total\r\nAna;10\r\nLuis;0,3");
  });

  it("recuento en singular, plural y con filtro", () => {
    const n: [string, string] = ["cliente", "clientes"];
    expect(recuento(12, 12, n)).toBe("12 clientes");
    expect(recuento(1, 1, n)).toBe("1 cliente");
    expect(recuento(3, 12, n)).toBe("3 de 12 clientes");
  });
});

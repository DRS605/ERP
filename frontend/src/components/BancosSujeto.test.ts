import { describe, it, expect } from "vitest";
import {
  aplicarComprobacion, cuentaDelError, cuerpoBancos, filaDesde, filasDesde, formatearIban, fusionarBancos, ibanPredeterminado,
  marcarPredeterminada, normalizarIban, revisarBancos, type BancosSujeto, type ComprobacionIban, type FilaCuenta,
} from "./BancosSujeto";

const EXISTENTE: BancosSujeto = {
  sujetoId: "s1",
  cuentas: [
    {
      id: "b1", iban: "ES9121000418450200051332", ibanFormateado: "ES91 2100 0418 4502 0005 1332", bic: "CAIXESBBXXX", entidad: "CaixaBank", titular: null,
      predeterminadaCobros: true, predeterminadaPagos: false, activa: true, notas: null, esSepa: true, ibanValido: true,
    },
    {
      id: "b2", iban: "ES7000491500010512345678", ibanFormateado: "ES70 0049 1500 0105 1234 5678", bic: "BSCHESMMXXX", entidad: "Banco Santander", titular: "Levante Pagos SL",
      predeterminadaCobros: false, predeterminadaPagos: true, activa: true, notas: "Anticipos", esSepa: true, ibanValido: true,
    },
  ],
  fichas: [],
};

const nueva = (clave: string, iban: string, extra: Partial<FilaCuenta> = {}): FilaCuenta => ({
  clave, iban, entidad: "", bic: "", titular: "", notas: "", predeterminadaCobros: false, predeterminadaPagos: false, activa: true,
  comprobacion: null, propuestos: null, ...extra,
});

const COMPROBACION_CAJAMAR: ComprobacionIban = {
  valido: true, iban: "ES4330580099062712345678", formateado: "ES43 3058 0099 0627 1234 5678", pais: "ES", esSepa: true,
  entidad: "Cajamar Caja Rural", bic: "CCRIES2AXXX", error: null,
};

describe("IBAN en la pestaña Bancos", () => {
  it("normaliza y formatea como el servidor", () => {
    expect(normalizarIban(" es91-2100.0418 4502 0005 1332 ")).toBe("ES9121000418450200051332");
    expect(normalizarIban("IBAN ES9121000418450200051332")).toBe("ES9121000418450200051332");
    expect(formatearIban("es9121000418450200051332")).toBe("ES91 2100 0418 4502 0005 1332");
    expect(formatearIban("GB29NWBK60161331926819")).toBe("GB29 NWBK 6016 1331 9268 19");
  });

  it("una cuenta guardada con IBAN erróneo se marca para corregirla", () => {
    const f = filaDesde({ ...EXISTENTE.cuentas[0], ibanValido: false });
    expect(f.comprobacion).toMatchObject({ valido: false });
    expect(revisarBancos([f])).toMatchObject({ clave: "b1", mensaje: "Este IBAN no es válido: corrígelo." });
  });
});

describe("Cuerpo de PUT /sujetos/{id}/bancos", () => {
  it("manda la lista completa con ids, IBAN normalizado y null en lo vacío", () => {
    const filas = [...filasDesde(EXISTENTE), nueva("n1", "es43 3058 0099 0627 1234 5678", { titular: "  " })];
    expect(cuerpoBancos(filas).cuentas).toEqual([
      { id: "b1", iban: "ES9121000418450200051332", bic: "CAIXESBBXXX", entidad: "CaixaBank", titular: null, notas: null, predeterminadaCobros: true, predeterminadaPagos: false, activa: true },
      { id: "b2", iban: "ES7000491500010512345678", bic: "BSCHESMMXXX", entidad: "Banco Santander", titular: "Levante Pagos SL", notas: "Anticipos", predeterminadaCobros: false, predeterminadaPagos: true, activa: true },
      { id: null, iban: "ES4330580099062712345678", bic: null, entidad: null, titular: null, notas: null, predeterminadaCobros: false, predeterminadaPagos: false, activa: true },
    ]);
  });

  it("una cuenta de baja nunca va como predeterminada", () => {
    const [f] = filasDesde(EXISTENTE);
    expect(cuerpoBancos([{ ...f, activa: false }]).cuentas[0]).toMatchObject({ activa: false, predeterminadaCobros: false, predeterminadaPagos: false });
  });
});

describe("IBAN que lleva la ficha en un alta", () => {
  it("es el de la predeterminada para su uso, o el de la primera activa", () => {
    const filas = filasDesde(EXISTENTE);
    expect(ibanPredeterminado(filas, "cobros")).toBe("ES9121000418450200051332");
    expect(ibanPredeterminado(filas, "pagos")).toBe("ES7000491500010512345678");
    const sinMarcas = filas.map((f) => ({ ...f, predeterminadaCobros: false, predeterminadaPagos: false }));
    expect(ibanPredeterminado(sinMarcas, "pagos")).toBe("ES9121000418450200051332");
    expect(ibanPredeterminado([{ ...filas[0], activa: false }], "cobros")).toBeNull();
    expect(ibanPredeterminado([], "cobros")).toBeNull();
  });
});

describe("Predeterminada por uso", () => {
  it("marcar una quita la marca a las demás solo de ese uso", () => {
    const filas = marcarPredeterminada(filasDesde(EXISTENTE), "b2", "cobros", true);
    expect(filas.map((f) => [f.predeterminadaCobros, f.predeterminadaPagos])).toEqual([[false, false], [true, true]]);
  });

  it("desmarcar no toca las demás", () => {
    const filas = marcarPredeterminada(filasDesde(EXISTENTE), "b2", "pagos", false);
    expect(filas.map((f) => [f.predeterminadaCobros, f.predeterminadaPagos])).toEqual([[true, false], [false, false]]);
  });
});

describe("Comprobación del IBAN al salir del campo", () => {
  it("propone banco y BIC y formatea el IBAN", () => {
    const f = aplicarComprobacion(nueva("n1", "ES4330580099062712345678"), COMPROBACION_CAJAMAR);
    expect(f).toMatchObject({ iban: "ES43 3058 0099 0627 1234 5678", entidad: "Cajamar Caja Rural", bic: "CCRIES2AXXX", comprobacion: COMPROBACION_CAJAMAR });
  });

  it("no pisa banco ni BIC escritos a mano, pero sí los que propuso otra comprobación", () => {
    const manual = aplicarComprobacion(nueva("n1", "ES4330580099062712345678", { entidad: "Cajamar Oficina 12", bic: "CCRIES2A099" }), COMPROBACION_CAJAMAR);
    expect(manual).toMatchObject({ entidad: "Cajamar Oficina 12", bic: "CCRIES2A099" });

    const primera = aplicarComprobacion(nueva("n1", "ES9121000418450200051332"), {
      ...COMPROBACION_CAJAMAR, iban: "ES9121000418450200051332", formateado: "ES91 2100 0418 4502 0005 1332", entidad: "CaixaBank", bic: "CAIXESBBXXX",
    });
    const cambiada = aplicarComprobacion({ ...primera, iban: "ES4330580099062712345678" }, COMPROBACION_CAJAMAR);
    expect(cambiada).toMatchObject({ entidad: "Cajamar Caja Rural", bic: "CCRIES2AXXX" });
  });

  it("un IBAN erróneo queda marcado con el motivo y no deja guardar", () => {
    const error = "El IBAN «ES7621000418450200051332» no es válido: los dígitos de control no cuadran.";
    const f = aplicarComprobacion(nueva("n1", "ES7621000418450200051332", { entidad: "CaixaBank" }), {
      valido: false, iban: "ES7621000418450200051332", formateado: null, pais: "ES", esSepa: false, entidad: null, bic: null, error,
    });
    expect(f.entidad).toBe("CaixaBank");
    expect(revisarBancos([f])).toEqual({ clave: "n1", mensaje: error });
  });
});

describe("Errores antes de ir al servidor", () => {
  it("cuenta sin IBAN", () => {
    expect(revisarBancos([...filasDesde(EXISTENTE), nueva("n1", "  ")])).toEqual({ clave: "n1", mensaje: "Cuenta bancaria: escribe el IBAN o quita la cuenta." });
  });

  it("la misma cuenta dos veces aunque se escriba distinto", () => {
    expect(revisarBancos([...filasDesde(EXISTENTE), nueva("n1", "es70 0049 1500 0105 1234 5678")])).toEqual({
      clave: "n1", mensaje: "La cuenta ES70 0049 1500 0105 1234 5678 está repetida.",
    });
  });

  it("sin errores", () => {
    expect(revisarBancos(filasDesde(EXISTENTE))).toBeNull();
    expect(revisarBancos([])).toBeNull();
  });
});

describe("Cuenta a la que se refiere un error del servidor", () => {
  const filas = [...filasDesde(EXISTENTE), nueva("n1", "ES43 3058 0099 0627 1234 5678")];
  it.each([
    ["Cuenta ES70 0049 1500 0105 1234 5678: el BIC «X» no es válido.", "b2"],
    ["La cuenta ES9121000418450200051332 está repetida.", "b1"],
    ["El IBAN «ES4330580099062712345678» no es válido: los dígitos de control no cuadran.", "n1"],
    ["No se han podido guardar las cuentas.", null],
  ])("%s", (mensaje, clave) => {
    expect(cuentaDelError(filas, mensaje)).toBe(clave);
  });
});

describe("Fusión con las cuentas que ya tenía el sujeto", () => {
  it("no pierde ninguna de las suyas y añade las nuevas", () => {
    const r = fusionarBancos(filasDesde(EXISTENTE), [nueva("n1", "ES4330580099062712345678")]);
    expect(r.map((f) => [f.id ?? f.clave, f.predeterminadaCobros, f.predeterminadaPagos])).toEqual([
      ["b1", true, false], ["b2", false, true], ["n1", false, false],
    ]);
  });

  it("una escrita con un IBAN que ya tenía completa esa cuenta en vez de repetirla", () => {
    const r = fusionarBancos(filasDesde(EXISTENTE), [nueva("n1", "es70 0049 1500 0105 1234 5678", { notas: "Pagos de campaña" })]);
    expect(r).toHaveLength(2);
    expect(r[1]).toMatchObject({ id: "b2", titular: "Levante Pagos SL", notas: "Pagos de campaña", predeterminadaPagos: true });
  });

  it("las marcas de predeterminada escritas en la ficha mandan sobre las que tenía", () => {
    const r = fusionarBancos(filasDesde(EXISTENTE), [nueva("n1", "ES4330580099062712345678", { predeterminadaCobros: true })]);
    expect(r.map((f) => [f.id ?? f.clave, f.predeterminadaCobros, f.predeterminadaPagos])).toEqual([
      ["b1", false, false], ["b2", false, true], ["n1", true, false],
    ]);
  });

  it("las filas locales que ya eran del sujeto (con id) no se duplican", () => {
    const r = fusionarBancos(filasDesde(EXISTENTE), filasDesde(EXISTENTE));
    expect(r.map((f) => f.id)).toEqual(["b1", "b2"]);
  });
});

// T7b1 en la interfaz clásica: el maestro de comerciales (Terceros → Comerciales / Agentes) lista código, clase,
// NIF, de quién depende, comisión general y nº de clientes, y se edita en la ficha React (el diálogo plano se retiró);
// el análisis de gestión muestra las comisiones con el % medio que sale de las reglas congeladas en cada línea y, desde
// T7b2, un «Liquidar» por comercial que abre su ficha en la pestaña Liquidaciones.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const COMERCIALES = [
  {
    id: "c1", codigo: "1", nombre: "Lucía Ferrer", nifFiscal: "44444444A", tipo: "Vendedor", comisionPorcentaje: 2,
    responsable: null, numClientes: 1, activo: true, comisiones: [],
  },
  {
    id: "c2", codigo: "2", nombre: "Pablo Sanz", nifFiscal: "33333333P", tipo: "Vendedor", comisionPorcentaje: 4,
    responsable: "Lucía Ferrer", numClientes: 2, activo: true, comisiones: [],
  },
  {
    id: "c3", codigo: "3", nombre: "Agentes Mediterráneo SL", nifFiscal: "B46222220", tipo: "Agente", comisionPorcentaje: 5,
    responsable: null, numClientes: 0, activo: false, comisiones: [],
  },
];

describe("Interfaz clásica: comerciales completos", () => {
  let ui: InterfazClasica;
  const marco = () => ui.doc.querySelector("iframe.ficha-react") as HTMLIFrameElement | null;
  const ruta = (fr: HTMLIFrameElement) => new URL(fr.src).pathname;
  const fila = (codigo: string) => [...ui.doc.querySelectorAll("tr")].find((tr) => tr.querySelector("td.mono")?.textContent === codigo)!;
  const pedidas = (prefijo: string) => ui.peticiones.filter((p) => p.metodo === "GET" && p.url.startsWith(prefijo)).length;

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/comerciales", { cuerpo: COMERCIALES });
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("lista código, clase, NIF, responsable, comisión y clientes, y abre la ficha React", async () => {
    ui.win.ir("cfg_comerciales");
    await ui.esperar();
    const cabecera = [...ui.doc.querySelectorAll("th")].map((th) => th.textContent);
    expect(cabecera).toEqual(expect.arrayContaining(["Código", "Comercial", "Clase", "NIF", "Depende de", "Comisión", "Clientes"]));
    expect(fila("2").textContent).toContain("Pablo Sanz");
    expect(fila("2").textContent).toContain("33333333P");
    expect(fila("2").textContent).toContain("Lucía Ferrer");
    expect(fila("2").textContent).toContain("4 %");
    expect(fila("3").textContent).toContain("Agente");
    expect(fila("3").textContent).toContain("De baja");
    // Ya no se borra desde la lista: la baja y la eliminación están en la ficha.
    expect(fila("2").closest("table")!.textContent).not.toContain("Borrar");

    // Toda la fila abre la ficha (también el botón).
    fila("2").click();
    await ui.esperar();
    expect(ruta(marco()!)).toBe("/app/ficha/comercial/c2");

    // Al guardar en la ficha, se cierra y se recarga la lista.
    const antes = pedidas("/comerciales");
    ui.win.dispatchEvent(new ui.win.MessageEvent("message", {
      data: { tipo: "alxor.ficha", accion: "guardada", mensaje: "Comercial «Pablo Sanz» guardado.", id: "c2" },
      origin: ui.win.location.origin, source: marco()!.contentWindow as MessageEventSource,
    }));
    await ui.esperar();
    expect(marco()).toBeNull();
    expect(ui.textoToast()).toBe("Comercial «Pablo Sanz» guardado.");
    expect(pedidas("/comerciales")).toBeGreaterThan(antes);

    ui.boton("+ Nuevo comercial").click();
    await ui.esperar();
    expect(ruta(marco()!)).toBe("/app/ficha/comercial/nuevo");
  });

  it("el análisis de gestión muestra las comisiones con clase, responsable y % medio", async () => {
    // El resto de informes del análisis no interesa aquí: no hay datos (cada panel se omite).
    ui.responder(/\/(informes|analitica|proyectos|grupo)\//, { estado: 404, cuerpo: {} });
    ui.responder("/informes/comisiones", {
      cuerpo: {
        desde: "2026-01-01", hasta: "2026-12-31", baseTotal: 6450, comisionTotal: 315,
        comerciales: [
          { comercialId: "c2", codigo: "2", comercial: "Pablo Sanz", tipo: "Vendedor", responsable: "Lucía Ferrer", comisionPorcentaje: 4, numFacturas: 6, baseFacturada: 5550, porcentajeMedio: 4.92, comision: 273 },
          { comercialId: "c3", codigo: "3", comercial: "Agentes Mediterráneo SL", tipo: "Agente", responsable: null, comisionPorcentaje: 5, numFacturas: 2, baseFacturada: 900, porcentajeMedio: 3, comision: 42 },
        ],
      },
    });
    ui.win.ir("gestion");
    await ui.esperar();
    (ui.doc.querySelector('[data-gtab="cobros"]') as HTMLButtonElement).click();
    await ui.esperar();
    const tabla = [...ui.doc.querySelectorAll("table")].find((t) => t.textContent!.includes("% medio"))!;
    expect(tabla).toBeTruthy();
    const filaPablo = [...tabla.querySelectorAll("tr")].find((tr) => tr.textContent!.includes("Pablo Sanz"))!;
    expect(filaPablo.textContent).toContain("Lucía Ferrer");
    expect(filaPablo.textContent).toContain("4 %");
    expect(filaPablo.textContent).toMatch(/4,92\s?%/);
    const filaAgente = [...tabla.querySelectorAll("tr")].find((tr) => tr.textContent!.includes("Agentes Mediterráneo SL"))!;
    expect(filaAgente.querySelector(".pill")?.textContent).toBe("Agente");

    // T7b2: «Liquidar» abre la ficha React del comercial en su pestaña Liquidaciones, con el periodo del informe.
    (filaAgente.querySelector("button") as HTMLButtonElement).click();
    await ui.esperar();
    const fr = marco()!;
    expect(ruta(fr)).toBe("/app/ficha/comercial/c3");
    const consulta = new URL(fr.src).searchParams;
    expect(consulta.get("pestana")).toBe("liquidaciones");
    expect(consulta.get("desde")).toBe("2026-01-01");
    expect(consulta.get("hasta")).toBe("2026-12-31");

    // Si se liquidó algo en la ficha, al cerrarla se vuelve a pedir el análisis.
    const antes = pedidas("/informes/comisiones");
    for (const accion of ["cambio", "cerrada"]) {
      ui.win.dispatchEvent(new ui.win.MessageEvent("message", {
        data: { tipo: "alxor.ficha", accion }, origin: ui.win.location.origin, source: fr.contentWindow as MessageEventSource,
      }));
    }
    await ui.esperar();
    expect(marco()).toBeNull();
    expect(pedidas("/informes/comisiones")).toBeGreaterThan(antes);
  });
});

// T6a en la interfaz clásica: las listas de clientes y de proveedores muestran por defecto los de alta; el filtro
// «Estado» añade los dados de baja, que llevan su marca. La baja, la reactivación y el borrado se hacen en la ficha
// (la React, que abre la clásica en un marco).
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const pagina = (elementos: unknown[]) => ({ elementos, total: elementos.length, pagina: 1, totalPaginas: 1 });
const CLIENTE = { id: "c1", codigo: "C001", nombre: "Frutas Levante SL", nifFiscal: "B12345674", email: null, porcentajeIrpfDefecto: 0, activo: true };
const CLIENTE_BAJA = { ...CLIENTE, id: "c2", codigo: "C002", nombre: "Frutas Cerradas SL", activo: false, fechaBaja: "2026-12-20T10:00:00Z" };
const PROVEEDOR = { id: "p1", codigo: "P001", nombre: "Envases Sur SL", nifFiscal: "B76543210", esAcreedor: false, formaPago: "Transferencia", porcentajeIrpfDefecto: 0, activo: true };
const PROVEEDOR_BAJA = { ...PROVEEDOR, id: "p2", codigo: "P002", nombre: "Envases <Viejos> SL", activo: false };

describe("Interfaz clásica: clientes y proveedores dados de baja", () => {
  let ui: InterfazClasica;
  const lista = () => ui.doc.getElementById("lsRes")!;
  const fila = (texto: string) => [...lista().querySelectorAll("tbody tr")].find((tr) => tr.textContent!.includes(texto)) as HTMLElement | undefined;
  const buscadas = (ruta: string) => ui.peticiones.filter((p) => p.metodo === "GET" && p.url.split("?")[0] === ruta).map((p) => p.url);
  const ultima = (ruta: string) => buscadas(ruta)[buscadas(ruta).length - 1];

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/clientes/buscar", (p) => ({ cuerpo: pagina(p.url.includes("incluirInactivos=true") ? [CLIENTE, CLIENTE_BAJA] : [CLIENTE]) }));
    ui.responder("/clientes", (p) => ({ cuerpo: p.url.includes("incluirInactivos=true") ? [CLIENTE, CLIENTE_BAJA] : [CLIENTE] }));
    ui.responder("/proveedores/buscar", (p) => ({ cuerpo: pagina(p.url.includes("incluirInactivos=true") ? [PROVEEDOR, PROVEEDOR_BAJA] : [PROVEEDOR]) }));
    ui.responder("/contabilidad/subcuentas", { cuerpo: [] });
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("clientes: el filtro «Estado» trae también los de baja y los marca", async () => {
    ui.win.ir("clientes");
    await ui.esperar();
    const estado = ui.doc.getElementById("lf_cl_est") as HTMLSelectElement;
    expect([...estado.options].map((o) => o.textContent)).toEqual(["De alta", "De alta y de baja"]);
    expect(buscadas("/clientes/buscar").every((u) => !u.includes("incluirInactivos"))).toBe(true);
    expect(fila("Frutas Cerradas SL")).toBeUndefined();

    estado.value = "true";
    estado.dispatchEvent(new ui.win.Event("change"));
    await ui.esperar();
    expect(ultima("/clientes/buscar")).toContain("incluirInactivos=true");
    const deBaja = fila("Frutas Cerradas SL")!;
    expect(deBaja.querySelector(".pill.neg")?.textContent).toBe("De baja");
    expect(deBaja.querySelector(".pill.neg")?.getAttribute("title")).toMatch(/^De baja desde el \d{1,2}\/12\/2026$/);
    expect(fila("Frutas Levante SL")!.querySelector(".pill.neg")).toBeNull();
  });

  it("clientes: el resumen cuenta los registrados y cuántos siguen de alta", async () => {
    ui.win.ir("clientes");
    await ui.esperar();
    expect(buscadas("/clientes")).toContain("/clientes?incluirInactivos=true");
    const kpi = (etiqueta: string) =>
      [...ui.doc.querySelectorAll("#lsResumen .kpi")].find((k) => k.querySelector(".lbl")?.textContent === etiqueta) as HTMLElement;
    expect(kpi("Clientes registrados").querySelector(".val")?.textContent).toBe("2");
    expect(kpi("Activos").querySelector(".val")?.textContent).toBe("1");
    expect(kpi("Activos").querySelector(".pill")?.textContent).toBe("50%");
  });

  it("proveedores: mismo filtro, y el nombre se muestra escapado", async () => {
    ui.win.ir("proveedores");
    await ui.esperar();
    const estado = ui.doc.getElementById("lf_pv_est") as HTMLSelectElement;
    estado.value = "true";
    estado.dispatchEvent(new ui.win.Event("change"));
    await ui.esperar();
    expect(ultima("/proveedores/buscar")).toContain("incluirInactivos=true");
    const deBaja = fila("Envases <Viejos> SL")!;
    expect(deBaja.querySelector(".pill.neg")?.textContent).toBe("De baja");
    expect(deBaja.querySelector(".pill.neg")?.getAttribute("title")).toBe("De baja");
    expect(fila("Envases Sur SL")!.querySelector(".pill.neg")).toBeNull();
  });
});

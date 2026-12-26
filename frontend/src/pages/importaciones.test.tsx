import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { facturaCompraAbierta, facturaCompraEnLista, pagosDeFacturaCompra } from "../lib/facturasCompra.fixture";
import { declaracionDua, duaEnLista, FACTURA_IMPORTADA, inicioDua, MRN } from "../lib/importaciones.fixture";
import { ProveedorToast } from "../lib/toast";
import { FacturasCompra } from "./FacturasCompra";
import { Importaciones } from "./Importaciones";

const DIRECTA = declaracionDua({ id: "d2", numeroCompleto: "FC2026/00004", numeroFacturaProveedor: "26ES00280110000034", proveedorId: null, proveedorTexto: "Aduana · Barajas", total: 270.5, vencimientos: [{ numero: 1, fecha: "2026-12-15", importe: 270.5 }] }, { pago: "Aduana", aduana: "Barajas" });
const SUYA = { id: "f9", numero: "FC2026/00003" };

let rutas: Record<string, unknown>;
function montar(ruta: string) {
  const router = createMemoryRouter([
    { path: "/importaciones/:id?", element: <Importaciones /> }, { path: "/facturas-compra/:id?", element: <FacturasCompra /> }, { path: "*", element: <p>Otra pantalla</p> },
  ], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const donde = (router: ReturnType<typeof montar>) => router.state.location.pathname + router.state.location.search;
const boton = (nombre: string | RegExp) => screen.findByRole("button", { name: nombre });
const calculada = () => post.mock.calls.filter(([ruta]) => ruta === "/compras/facturas/calcular").slice(-1)[0]?.[1]?.factura;

beforeEach(() => {
  permisos.sin = "";
  const dua = declaracionDua();
  rutas = {
    "/compras/importaciones": { declaraciones: [duaEnLista(DIRECTA, { representanteId: null, representante: null, situacion: "PorPagar" }), duaEnLista(dua)], hayMas: false },
    "/compras/importaciones/nueva": inicioDua(), "/compras/facturas": { facturas: [facturaCompraEnLista(FACTURA_IMPORTADA, { documentos: ["AC2026/00001"] })], hayMas: false },
    "/compras/facturas/d1": facturaCompraAbierta(dua), "/compras/facturas/d2": facturaCompraAbierta(DIRECTA), "/compras/facturas/f1": facturaCompraAbierta(FACTURA_IMPORTADA),
    "/compras/facturas/d1/pagos": pagosDeFacturaCompra({ total: 0, pendiente: 0 }), "/compras/facturas/d2/pagos": pagosDeFacturaCompra({ total: 270.5, pendiente: 270.5 }), "/compras/facturas/f1/pagos": pagosDeFacturaCompra({ total: 1000, pendiente: 1000 }),
    "/tipos-iva": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, clase: "Ordinario", activo: true }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, clase: "Ordinario", activo: true }],
  };
  for (const f of [get, post, put, del, archivo]) f.mockReset();
  get.mockImplementation((ruta: string) => Promise.resolve(rutas[ruta.split("?")[0]] ?? []));
  post.mockImplementation((ruta: string) => Promise.resolve(ruta === "/compras/facturas/calcular" ? { factura: dua, avisos: [] } : dua));
  put.mockResolvedValue(dua);
});

describe("Importaciones", () => {
  it("la lista dice quién ha pagado cada declaración y qué falta", async () => {
    const router = montar("/importaciones?situacion=PorLiquidar");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/importaciones?situacion=PorLiquidar"));
    const fila = (await screen.findByText(MRN)).closest("tr")!;
    for (const texto of ["Aduanas Levante", "Pendiente de liquidar", "FC2026/00002", "Factura INV-1", "270,50 €"]) expect(within(fila).getAllByText((_, e) => e?.textContent?.replace(/\u00a0/g, " ") === texto).length).toBeGreaterThan(0);
    expect(within(screen.getByText("26ES00280110000034").closest("tr")!).getByText("Directo a la aduana")).toBeTruthy();
    fireEvent.click(fila);
    await waitFor(() => expect(donde(router)).toContain("/importaciones/d1"));
  });

  it("de las facturas pendientes se pasa a su declaración, con lo que valen y el IVA de sus artículos", async () => {
    const router = montar("/importaciones?vista=pendientes");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/facturas?sinDua=true"));
    fireEvent.click(await screen.findByRole("checkbox", { name: "Seleccionar INV-1" }));
    fireEvent.click(await boton("Registrar DUA"));
    await waitFor(() => expect(donde(router)).toBe("/importaciones/nuevo?facturas=f1"));
    expect(((await screen.findByLabelText("Valor en aduana (€)")) as HTMLInputElement).value).toBe("1000");
    expect(get).toHaveBeenCalledWith("/compras/importaciones/nueva?factura=f1");
    expect(screen.getByRole("button", { name: "Aduanas Levante" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "AC2026/00001" })).toBeTruthy();

    fireEvent.change(screen.getByLabelText("Importe de Derechos de importación"), { target: { value: "50" } });
    await waitFor(() => expect(calculada()?.dua.impuestos[0].base).toBe(1050));
    expect((screen.getByLabelText(/^Base de/) as HTMLInputElement).value).toBe("1050");

    // Sin el número no se registra.
    fireEvent.click(await boton(/Registrar declaración/));
    expect(await screen.findByText("Indica el número de referencia (MRN) de la declaración.")).toBeTruthy();
    fireEvent.change(screen.getByLabelText("Nº de referencia (MRN)"), { target: { value: MRN.toLowerCase() } });
    fireEvent.click(await boton(/Registrar declaración/));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/facturas", expect.objectContaining({
      proveedorId: "ag1", numeroFacturaProveedor: MRN, dua: expect.objectContaining({ clase: "Importacion", pago: "Representante", valorEnAduana: 1000, facturas: ["f1"] }),
    })));
    await waitFor(() => expect(donde(router)).toBe("/importaciones/d1"));
  });

  it("pagada en la aduana no lleva representante, y el IVA puede ir al modelo 303", async () => {
    montar("/importaciones/nuevo?facturas=f1");
    fireEvent.click(await boton("Directo a la aduana"));
    fireEvent.click(await boton("Diferido al modelo 303"));
    expect(screen.queryByText("Representante aduanero", { selector: "span" })).toBeNull();
    expect(screen.getByLabelText("Forma de pago")).toBeTruthy();
    await waitFor(() => expect(calculada()).toMatchObject({ proveedorId: null, dua: { pago: "Aduana", diferido: true } }));
  });

  it("la rectificación parte de la declaración, con su mismo número y sin importes", async () => {
    montar("/importaciones/nuevo?rectifica=d1");
    expect(((await screen.findByLabelText("Nº de referencia (MRN)")) as HTMLInputElement).value).toBe(MRN);
    expect(screen.getByText("Declaración rectificada")).toBeTruthy();
    expect((screen.getByLabelText("Valor en aduana (€)") as HTMLInputElement).value).toBe("");
    // Las facturas son las de la declaración.
    expect(screen.queryByRole("button", { name: "+ Añadir facturas" })).toBeNull();
    fireEvent.change(screen.getByLabelText(/^Base de/), { target: { value: "-100" } });
    await waitFor(() => expect(calculada()?.dua).toMatchObject({ clase: "Rectificacion", anteriorId: "d1", impuestos: [{ codigoIva: "IVA21", base: -100 }] }));
  });

  it("la ficha corrige los aranceles y las bases los siguen", async () => {
    montar("/importaciones/d1");
    const importe = await screen.findByLabelText("Importe de Derechos de importación");
    expect(await boton("Factura del representante")).toBeTruthy();
    fireEvent.change(importe, { target: { value: "80" } });
    expect((screen.getByLabelText(/^Base de/) as HTMLInputElement).value).toBe("1080");
    fireEvent.click(await boton(/^Guardar/));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/compras/facturas/d1", expect.objectContaining({
      lineas: [expect.objectContaining({ id: "g1", precioUnitario: 80, cuenta: "600" })], dua: expect.objectContaining({ impuestos: [expect.objectContaining({ base: 1080, cuota: null })] }),
    })));
  });

  it("con la factura del representante ya no cambia de importe ni se anula", async () => {
    rutas["/compras/facturas/d1"] = facturaCompraAbierta(declaracionDua(), { liquidaciones: [SUYA], declaraciones: [{ id: "d3", numero: "FC2026/00005", mrn: "LC2600001", clase: "Complementaria", fechaAdmision: "2026-12-20", estado: "Registrado" }] });
    montar("/importaciones/d1");
    expect(await boton("FC2026/00003")).toBeTruthy();
    expect(screen.getByText("Liquidado")).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
    expect(screen.queryByLabelText("Importe de Derechos de importación")).toBeNull();
    expect(await boton("FC2026/00005")).toBeTruthy();
    expect(within(screen.getByRole("table", { name: "Aranceles y gravámenes" })).getByText(/A00/)).toBeTruthy();
    // Las notas sí se guardan.
    fireEvent.click(screen.getByRole("tab", { name: "Notas" }));
    fireEvent.change(await screen.findByLabelText("Notas internas"), { target: { value: "Revisado" } });
    fireEvent.click(await boton(/^Guardar/));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/compras/facturas/d1", expect.objectContaining({ notasInternas: "Revisado" })));
  });

  it("la que se paga en la aduana tiene su vencimiento, y se anula con su motivo", async () => {
    montar("/importaciones/d2");
    fireEvent.click(await screen.findByRole("tab", { name: "Vencimientos y pagos" }));
    expect(await boton("Registrar pago")).toBeTruthy();
    fireEvent.click(await boton("Anular"));
    const dialogo = await screen.findByRole("dialog");
    expect(dialogo.textContent).toContain("vuelven a quedar pendientes de DUA");
    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: "Duplicada" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Anular" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/facturas/d2/anular", { motivo: "Duplicada" }));
  });

  it("quien solo consulta no registra ni corrige", async () => {
    permisos.sin = "gasto.gestionar";
    montar("/importaciones?vista=pendientes");
    fireEvent.click(await screen.findByRole("checkbox", { name: "Seleccionar INV-1" }));
    expect(screen.queryByRole("button", { name: "Registrar DUA" })).toBeNull();
    expect(screen.queryByRole("button", { name: "+ Nueva declaración" })).toBeNull();
  });
});

describe("Importaciones en las facturas de compra", () => {
  it("la factura de fuera de la Unión lleva a su declaración, y sin ella la registra", async () => {
    const router = montar("/facturas-compra/f1");
    fireEvent.click(await boton("Registrar DUA"));
    await waitFor(() => expect(donde(router)).toBe("/importaciones/nuevo?facturas=f1"));
  });

  it("con su declaración registrada, la enlaza", async () => {
    rutas["/compras/facturas/f1"] = facturaCompraAbierta(FACTURA_IMPORTADA, { declaraciones: [{ id: "d1", numero: "FC2026/00002", mrn: MRN, clase: "Importacion", fechaAdmision: "2026-12-14", estado: "Registrado" }] });
    const router = montar("/facturas-compra/f1");
    const suya = await boton(MRN);
    expect(screen.queryByRole("button", { name: "Registrar DUA" })).toBeNull();
    fireEvent.click(suya);
    await waitFor(() => expect(donde(router)).toBe("/importaciones/d1"));
  });

  it("en la lista, la declaración abre su propia ficha", async () => {
    rutas["/compras/facturas"] = { facturas: [facturaCompraEnLista(declaracionDua(), { dua: true })], hayMas: false };
    const router = montar("/facturas-compra?documento=sinDua");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/facturas?sinDua=true"));
    fireEvent.click((await screen.findByText("Declaración de importación")).closest("tr")!);
    await waitFor(() => expect(donde(router)).toBe("/importaciones/d1"));
  });
});

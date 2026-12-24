import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Empresa } from "./Empresa";
import { Parametros } from "./Parametros";
import { Modulos } from "./Modulos";

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}
const EMP = {
  id: "e1", nif: "B12345678", razonSocial: "Estudio Demo SL", regimenIva: "General", moneda: "EUR", pais: "ES",
  iban: "ES00", identificadorAcreedor: null, metodoValoracion: "Pmp", controlRiesgo: "Aviso",
  calle: "Calle Mayor 1", codigoPostal: "28001", poblacion: "Madrid", provincia: "Madrid",
  telefono: null, web: null, emailContacto: null, colorPrincipal: "#34d399", textoPie: null, logoPng: null,
  plan: "Pyme", exigirDobleFactor: false, grupoId: "g1", modalidadFacturacion: "NoVerifactu",
};

describe("Configuración de empresa", () => {
  beforeEach(() => { get.mockReset(); put.mockReset(); });

  it("Empresa muestra los datos y guarda la plantilla", async () => {
    get.mockResolvedValue(EMP);
    put.mockResolvedValue(EMP);
    montar(Empresa);
    expect(await screen.findByText("Estudio Demo SL")).toBeInTheDocument();
    expect((await screen.findByLabelText("Razón social") as HTMLInputElement).value).toBe("Estudio Demo SL");
    fireEvent.change(screen.getByLabelText("Dirección"), { target: { value: "Calle Nueva 2" } });
    fireEvent.click(screen.getByText("Guardar datos"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/empresas/actual/plantilla", expect.objectContaining({ calle: "Calle Nueva 2" })));
  });

  it("Los impresos salen sin color si no se elige uno, y se le puede poner y quitar", async () => {
    get.mockResolvedValue({ ...EMP, colorPrincipal: null });
    put.mockResolvedValue(EMP);
    montar(Empresa);
    const conColor = await screen.findByLabelText("Imprimir con el color de la empresa") as HTMLInputElement;
    expect(conColor.checked).toBe(false);
    expect(screen.queryByLabelText("Color de la empresa")).toBeNull();
    fireEvent.click(conColor);
    fireEvent.change(screen.getByLabelText("Color de la empresa"), { target: { value: "#2f5d3a" } });
    fireEvent.click(screen.getByText("Guardar datos"));
    await waitFor(() => expect(put).toHaveBeenLastCalledWith("/empresas/actual/plantilla", expect.objectContaining({ colorPrincipal: "#2f5d3a", logoPngBase64: null })));

  });

  it("Quitar el color de la empresa devuelve los impresos al negro", async () => {
    get.mockResolvedValue({ ...EMP, colorPrincipal: "#2f5d3a" });
    put.mockResolvedValue(EMP);
    montar(Empresa);
    expect((await screen.findByLabelText("Color de la empresa") as HTMLInputElement).value).toBe("#2f5d3a");
    fireEvent.click(screen.getByLabelText("Imprimir con el color de la empresa"));
    expect(screen.getByText("Los documentos se imprimen en negro y grises.")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar datos"));
    await waitFor(() => expect(put).toHaveBeenLastCalledWith("/empresas/actual/plantilla", expect.objectContaining({ colorPrincipal: null })));
  });

  it("El logotipo se elige, se ve antes de guardar y se quita", async () => {
    get.mockResolvedValue({ ...EMP, logoPng: "QUJD" });
    put.mockResolvedValue(EMP);
    montar(Empresa);
    const imagen = () => screen.getByAltText("Logotipo de la empresa") as HTMLImageElement;
    expect((await screen.findByAltText("Logotipo de la empresa") as HTMLImageElement).src).toBe("data:image/png;base64,QUJD");

    const archivo = screen.getByLabelText("Archivo del logotipo");
    fireEvent.change(archivo, { target: { files: [new File(["x"], "logo.jpg", { type: "image/jpeg" })] } });
    expect(await screen.findByText("El logotipo debe ser una imagen PNG.")).toBeInTheDocument();
    expect(imagen().src).toBe("data:image/png;base64,QUJD");

    fireEvent.change(archivo, { target: { files: [new File(["png"], "logo.png", { type: "image/png" })] } });
    await waitFor(() => expect(imagen().src).toBe("data:image/png;base64,cG5n"));
    fireEvent.click(screen.getByText("Quitar"));
    expect(screen.queryByAltText("Logotipo de la empresa")).toBeNull();
    fireEvent.click(screen.getByText("Guardar datos"));
    await waitFor(() => expect(put).toHaveBeenLastCalledWith("/empresas/actual/plantilla", expect.objectContaining({ logoPngBase64: "" })));
  });

  it("Empresa cambia el método de valoración con un PUT inmediato", async () => {
    get.mockResolvedValue(EMP);
    put.mockResolvedValue(EMP);
    montar(Empresa);
    const sel = await screen.findByLabelText("Valoración de inventario");
    fireEvent.change(sel, { target: { value: "Fifo" } });
    await waitFor(() => expect(put).toHaveBeenCalledWith("/empresas/actual/metodo-valoracion", { metodoValoracion: "Fifo" }));
  });

  it("Empresa cambia la modalidad de facturación y explica qué se imprime", async () => {
    get.mockResolvedValue(EMP);
    put.mockResolvedValue({ ...EMP, modalidadFacturacion: "Sii" });
    montar(Empresa);
    const sel = await screen.findByLabelText("Modalidad") as HTMLSelectElement;
    expect(sel.value).toBe("NoVerifactu");
    expect(screen.getByText(/sin la leyenda VERI\*FACTU/)).toBeInTheDocument();
    fireEvent.change(sel, { target: { value: "Sii" } });
    await waitFor(() => expect(put).toHaveBeenCalledWith("/empresas/actual/modalidad-facturacion", { modalidadFacturacion: "Sii" }));
    expect(screen.getByText(/no incluye QR ni leyenda/)).toBeInTheDocument();
  });

  it("Parámetros guarda la codificación editada", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/parametros/codificacion") return Promise.resolve([{ entidad: "cliente", longitud: 6, prefijo: "C" }]);
      return Promise.resolve([]);
    });
    put.mockResolvedValue(undefined);
    montar(Parametros);
    const prefijo = await screen.findByLabelText("Prefijo cliente");
    fireEvent.change(prefijo, { target: { value: "CLI" } });
    fireEvent.click(screen.getByText("Guardar codificación"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/parametros/codificacion", [expect.objectContaining({ entidad: "cliente", prefijo: "CLI" })]));
  });

  it("Módulos lista por grupo y activa uno no-núcleo", async () => {
    get.mockResolvedValue([
      { clave: "contabilidad", nombre: "Contabilidad", grupo: "Finanzas", planMinimo: 1, nucleo: true, incluidoEnPlan: true, activo: true, personalizado: false },
      { clave: "produccion", nombre: "Producción", grupo: "Operaciones", planMinimo: 2, nucleo: false, incluidoEnPlan: true, activo: false, personalizado: false },
    ]);
    put.mockResolvedValue(undefined);
    montar(Modulos);
    expect(await screen.findByText("Producción")).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Activar Producción"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/modulos/produccion", { activo: true }));
  });
});

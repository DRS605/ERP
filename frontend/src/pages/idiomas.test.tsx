// V2d3 en React: el idioma de los documentos de un cliente, los nombres en otros idiomas y la copia en español.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { useState } from "react";
import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { NombresEnIdiomas } from "../components/NombresEnIdiomas";
import { cuerpoArticulo, formularioDe } from "../lib/articulos";
import { ARTICULO } from "../lib/articulos.fixture";
import { cuerpoCargoDefecto, formularioCargo } from "../lib/cargosDefecto";
import { facturaDePrueba, facturaEnLista } from "../lib/facturas.fixture";
import { nombreDeIdioma, traducidos, type EnIdiomas } from "../lib/idiomas";
import type { Cliente } from "../lib/tipos";
import { Facturas } from "./Facturas";
import { FichaCliente } from "./FichaCliente";
import { cuerpoForma, formularioDe as formularioDeForma } from "./FichaFormaPago";

const CLIENTE = { id: "c1", sujetoId: "s1", codigo: "1", nombre: "Obst GmbH", activo: true } as Cliente;
let datos: Record<string, unknown>;
beforeEach(() => {
  [get, post, put, del, archivo].forEach((f) => f.mockReset());
  datos = {
    "/facturas/lista": { hayMas: false, facturas: [facturaEnLista()] }, "/facturas/f1": facturaDePrueba({ idioma: "en" }),
    "/facturas/f1/cobro": { total: 121, cobrado: 0, pendiente: 121, situacion: "PorCobrar", cobros: [], vencimientos: [] }, "/facturas/f1/destinatarios": [],
  };
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  put.mockResolvedValue(CLIENTE);
  archivo.mockResolvedValue({ blob: new Blob(), nombre: null });
});

describe("El idioma de los documentos de un cliente", () => {
  const guardarCon = async (cliente: Cliente, idioma: string) => {
    render(<ProveedorToast><FichaCliente cliente={cliente} onCerrar={() => undefined} onGuardado={() => undefined} onCambio={() => undefined} /></ProveedorToast>);
    fireEvent.click(screen.getByRole("tab", { name: "Comercial" }));
    fireEvent.change(screen.getByLabelText("Idioma de los documentos"), { target: { value: idioma } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalled());
    return (put.mock.calls[0] as [string, Record<string, unknown>])[1].idioma;
  };
  it("se elige en su ficha", async () => { expect(await guardarCon(CLIENTE, "de")).toBe("de"); });
  it("en español es sin idioma", async () => { expect(await guardarCon({ ...CLIENTE, idioma: "fr" }, "es")).toBeNull(); });
});

describe("Los nombres en otros idiomas", () => {
  function Prueba({ inicial }: { inicial: EnIdiomas }) {
    const [valor, setValor] = useState(inicial);
    return <><NombresEnIdiomas id="x" que="Nombre" valor={valor} maxLength={200} onCambio={setValor} /><output>{JSON.stringify(traducidos(valor))}</output></>;
  }
  it("se añaden de uno en uno, y los vacíos no se guardan", () => {
    render(<Prueba inicial={{ en: "Navel orange" }} />);
    expect(screen.getByLabelText("Nombre en inglés")).toHaveValue("Navel orange");
    expect(screen.queryByLabelText("Nombre en alemán")).toBeNull();
    fireEvent.change(screen.getByLabelText("Nombre en otro idioma"), { target: { value: "de" } });
    fireEvent.change(screen.getByLabelText("Nombre en alemán"), { target: { value: " Navelorange " } });
    fireEvent.change(screen.getByLabelText("Nombre en inglés"), { target: { value: "" } });
    expect(screen.getByRole("status")).toHaveTextContent('{"de":"Navelorange"}');
    expect(screen.queryByRole("option", { name: "Alemán" })).toBeNull();
  });
  it("van con el artículo, la forma de pago y el cargo", () => {
    const en = { en: "Handling" };
    expect(cuerpoArticulo({ ...formularioDe(ARTICULO), nombreEnIdiomas: { en: "Manual ", fr: "" } }).nombreEnIdiomas).toEqual({ en: "Manual" });
    expect(cuerpoForma({ ...formularioDeForma(null), nombre: "Contado", nombreEnIdiomas: en }).nombreEnIdiomas).toEqual(en);
    expect(cuerpoCargoDefecto({ ...formularioCargo(null, "IVA21"), conceptoEnIdiomas: en }).conceptoEnIdiomas).toEqual(en);
  });
});

describe("Un documento en otro idioma", () => {
  const montar = async () => {
    const router = createMemoryRouter([{ path: "/facturas/:id?", element: <Facturas /> }], { initialEntries: ["/facturas/f1"] });
    render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
    return screen.findByRole("button", { name: "Imprimir" });
  };
  it("también se imprime en español", async () => {
    await montar();
    expect(screen.getByText("Emitida en").nextSibling).toHaveTextContent("inglés");
    fireEvent.click(screen.getByRole("button", { name: "Imprimir en español" }));
    await waitFor(() => expect(archivo).toHaveBeenCalled());
    expect(archivo.mock.calls[0][0]).toBe("/facturas/f1/pdf?idioma=es");
  });
  it("al enviarlo se dice en cuál va", async () => {
    await montar();
    fireEvent.click(screen.getByRole("button", { name: "Enviar" }));
    expect(await screen.findByText("El documento y el correo van en inglés, el idioma del cliente.")).toBeInTheDocument();
  });
  it("en español no se ofrece nada más", async () => {
    datos["/facturas/f1"] = facturaDePrueba();
    await montar();
    expect(screen.queryByRole("button", { name: "Imprimir en español" })).toBeNull();
    expect(nombreDeIdioma("es")).toBe("");
  });
});

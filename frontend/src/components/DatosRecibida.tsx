import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import type { DiferenciaRecibida, ProveedorLeido, Recibida } from "../lib/facturasRecibidas";
import { filtrosFacturasCompraApi, type FacturaCompraEnLista, type ListaFacturasCompra } from "../lib/facturasCompra";
import { fecha } from "../lib/format";
import { dineroEn, useDinero } from "../lib/moneda";
import { REGIMENES_IVA_PROVEEDOR } from "../lib/regimenIva";
import { sesion } from "../lib/sesion";
import type { RegimenIvaProveedor } from "../lib/tipos";
import { cantidadCon } from "../lib/unidades";
import { DatosDocumento } from "./DocumentoLeido";
import { Campo } from "./Ficha";
import { SelectorPais } from "./IdentidadFiscal";
import { Modal } from "./Modal";

/** Las líneas que no se facturan como se recibieron o se pidieron. */
export function DiferenciasRecibida({ diferencias }: { diferencias: DiferenciaRecibida[] }) {
  const { unitario } = useDinero();
  return (
    <>
      <h3 className="seccion-ficha">Diferencias con los albaranes y pedidos</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Diferencias con los albaranes y pedidos">
          <thead><tr><th>Artículo</th><th>Documento</th><th className="num">Cantidad</th><th className="num">Facturada</th><th className="num">Precio</th><th className="num">Facturado</th></tr></thead>
          <tbody>
            {diferencias.map((d, i) => (
              <tr key={i}>
                <td data-titulo="Artículo">{d.descripcion}</td>
                <td data-titulo="Documento" className="mono entero">{d.documento}</td>
                <td data-titulo="Cantidad" className="num">{cantidadCon(d.cantidadDocumento, d.unidad)}</td>
                <td data-titulo="Facturada" className={d.cantidadFactura === d.cantidadDocumento ? "num" : "num mal"}>{cantidadCon(d.cantidadFactura, d.unidad)}</td>
                <td data-titulo="Precio" className="num">{unitario(d.precioDocumento)}</td>
                <td data-titulo="Facturado" className={d.cantidadFactura === 0 || d.precioFactura === d.precioDocumento ? "num" : "num mal"}>{d.cantidadFactura !== 0 && unitario(d.precioFactura)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}

/** Quien expide un documento y todavía no tiene ficha, con lo que se ha leído de él para dársela. */
export function ProveedorSinFicha({ leido, onAlta }: { leido: ProveedorLeido; onAlta: (id: string) => Promise<void> }) {
  const [abierto, setAbierto] = useState(false);
  return (
    <div className="campo ancho-6 proveedor-sin-ficha">
      <DatosDocumento datos={[["Expedidor", leido.nombre], ["NIF", leido.nifFiscal ?? leido.nifIva], ["Población", leido.poblacion], ["Correo electrónico", leido.email]]} />
      {sesion.tienePermiso("gasto.gestionar") && <p><button type="button" className="btn small secondary" onClick={() => setAbierto(true)}>Nuevo proveedor</button></p>}
      {abierto && <AltaProveedor leido={leido} onCerrar={() => setAbierto(false)} onAlta={async (id) => { await onAlta(id); setAbierto(false); }} />}
    </div>
  );
}

function AltaProveedor({ leido, onAlta, onCerrar }: { leido: ProveedorLeido; onAlta: (id: string) => Promise<void>; onCerrar: () => void }) {
  const [f, setF] = useState(() => ({
    nombre: leido.nombre, nifFiscal: leido.nifFiscal ?? "", nifIva: leido.nifIva ?? "", calle: leido.calle ?? "", codigoPostal: leido.codigoPostal ?? "", poblacion: leido.poblacion ?? "", provincia: leido.provincia ?? "",
    pais: leido.pais || "ES", email: leido.email ?? "", telefono: leido.telefono ?? "", regimenIva: leido.regimenIva, iban: leido.iban ?? "",
  }));
  const poner = (cambio: Partial<typeof f>) => setF((x) => ({ ...x, ...cambio }));
  const texto = (id: keyof typeof f, etiqueta: string, ancho: 1 | 2 | 3 | 4 | 6, maximo: number) => (
    <Campo etiqueta={etiqueta} id={`apr_${id}`} ancho={ancho}><input id={`apr_${id}`} maxLength={maximo} value={f[id]} onChange={(e) => poner({ [id]: e.target.value })} /></Campo>
  );
  return (
    <Modal titulo="Nuevo proveedor" ancho={760} textoGuardar="Crear proveedor" onCerrar={onCerrar} onGuardar={async () => {
      if (!f.nombre.trim()) throw new Error("Indica el nombre del proveedor.");
      const cuerpo = Object.fromEntries(Object.entries(f).map(([k, v]) => [k, v.trim() || null]));
      const { id } = await api.post<{ id: string }>("/proveedores", { ...cuerpo, divisa: leido.divisa });
      await onAlta(id);
    }}>
      <div className="rejilla">
        {texto("nombre", "Razón social", 4, 200)}{texto("nifFiscal", "NIF", 2, 20)}
        {texto("calle", "Domicilio", 4, 200)}{texto("codigoPostal", "Código postal", 2, 10)}
        {texto("poblacion", "Población", 2, 100)}{texto("provincia", "Provincia", 2, 100)}
        <Campo etiqueta="País" id="apr_pais"><SelectorPais id="apr_pais" valor={f.pais} onCambio={(pais) => poner({ pais })} /></Campo>
        {texto("email", "Correo electrónico", 4, 200)}{texto("telefono", "Teléfono", 2, 30)}
        <Campo etiqueta="Régimen de IVA" id="apr_regimen" ancho={4}>
          <select id="apr_regimen" value={f.regimenIva} onChange={(e) => poner({ regimenIva: e.target.value as RegimenIvaProveedor })}>
            {REGIMENES_IVA_PROVEEDOR.map((r) => <option key={r.valor} value={r.valor}>{r.nombre}</option>)}
          </select>
        </Campo>
        {texto("nifIva", "NIF-IVA", 2, 20)}
        {texto("iban", "Cuenta bancaria (IBAN)", 4, 42)}
      </div>
    </Modal>
  );
}

/** Selecciona la factura de compra que ya está registrada y a la que corresponde el documento. */
export function VincularRecibida({ recibida: r, proveedorId, registradaId, onCerrar, onVincular }: {
  recibida: Recibida; proveedorId: string; registradaId?: string; onCerrar: () => void; onVincular: (facturaId: string) => Promise<void>;
}) {
  const [texto, setTexto] = useState(registradaId ? r.numeroFactura ?? "" : "");
  const [facturas, setFacturas] = useState<FacturaCompraEnLista[] | null>(null);
  const [elegida, setElegida] = useState(registradaId ?? "");
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    const espera = setTimeout(() => {
      api.get<ListaFacturasCompra>(`/compras/facturas${consultaDe(filtrosFacturasCompraApi({ texto, situacion: "", proveedorId, documento: "", desde: "", hasta: "" }))}`)
        .then((l) => { if (vigente) { setFacturas(l.facturas.filter((f) => f.situacion !== "Anulada" && !f.dua).slice(0, 50)); setError(""); } })
        .catch((e: Error) => vigente && setError(e.message));
    }, texto ? 250 : 0);
    return () => { vigente = false; clearTimeout(espera); };
  }, [texto, proveedorId]);
  return (
    <Modal titulo="Vincular a una factura registrada" ancho={760} textoGuardar="Vincular" onCerrar={onCerrar} onGuardar={() => {
      if (!elegida) throw new Error("Selecciona la factura de compra.");
      return onVincular(elegida);
    }}>
      <input className="buscador" type="search" aria-label="Buscar facturas de compra" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} />
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!facturas ? !error && <p className="muted">Cargando…</p> : facturas.length === 0 ? <p className="vacio-ficha">Sin facturas de compra.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Facturas de compra">
            <thead><tr><th aria-label="Seleccionar" /><th>Registro</th><th>Nº de factura</th><th>Fecha</th><th>Proveedor</th><th className="num">Total</th></tr></thead>
            <tbody>
              {facturas.map((f) => (
                <tr key={f.id} className={f.id === elegida ? "fila-activa" : undefined}>
                  <td><input type="radio" name="vr_factura" aria-label={`Factura ${f.numero}`} checked={f.id === elegida} onChange={() => setElegida(f.id)} /></td>
                  <td data-titulo="Registro" className="mono entero">{f.numero}</td>
                  <td data-titulo="Nº de factura" className="mono entero">{f.numeroProveedor}</td>
                  <td data-titulo="Fecha">{fecha(f.fechaFactura)}</td>
                  <td data-titulo="Proveedor">{f.proveedor}</td>
                  <td data-titulo="Total" className="num">{dineroEn(f.divisa).dinero(f.totalDivisa)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Modal>
  );
}

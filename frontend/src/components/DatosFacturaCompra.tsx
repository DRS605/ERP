import type { ReactNode } from "react";
import { nombreDocumento, type DocumentoExpedido } from "../lib/documentosCompra";
import type { FormularioFacturaCompra } from "../lib/facturasCompra";
import { conElSuyo, laDelProveedor, type MaestrosCompra } from "./CabeceraCompra";
import { CampoCentro } from "./CabeceraVenta";
import { CampoDivisa, type ControlDivisa } from "./CampoDivisa";
import { Campo, SelectorMaestro } from "./Ficha";

/** La cabecera de una factura de compra: con qué número y fecha la expide el proveedor, cuándo se registra y cómo se paga. */
export function CamposFacturaCompra({ form, poner, maestros, formaPago, formaPagoProveedor, documento, numeroDocumento, sinFicha, fijo, divisa, serie, tipo }: {
  form: FormularioFacturaCompra;
  poner: (cambio: Partial<FormularioFacturaCompra>) => void;
  maestros: MaestrosCompra;
  /** La que ya tenía: se ofrece aunque ahora esté de baja. */
  formaPago?: { id: string | null; nombre: string | null };
  formaPagoProveedor?: string | null;
  /** Lo expide la empresa en lugar del proveedor: se numera al registrarlo. */
  documento: DocumentoExpedido | null;
  numeroDocumento?: string | null;
  /** El proveedor no tiene ficha: su NIF se indica aquí. */
  sinFicha: boolean;
  /** El recibo o la autofactura ya se ha expedido, o la factura está rectificada: solo cambian los datos internos. */
  fijo?: boolean;
  divisa: ControlDivisa;
  serie?: ReactNode;
  /** Si es una factura o una rectificativa, mientras se puede elegir. */
  tipo?: ReactNode;
}) {
  return (
    <div className="rejilla">
      {tipo}
      {documento ? (
        <Campo etiqueta={nombreDocumento(documento, !!form.rectifica)} id="fcp_documento"><input id="fcp_documento" className="mono" disabled placeholder="Automático" value={numeroDocumento ?? ""} /></Campo>
      ) : (
        <>
          <Campo etiqueta="Nº de factura del proveedor" id="fcp_numero"><input id="fcp_numero" maxLength={60} disabled={fijo} value={form.numero} onChange={(e) => poner({ numero: e.target.value })} /></Campo>
          <Campo etiqueta="Fecha de la factura" id="fcp_factura">
            <input id="fcp_factura" type="date" disabled={fijo} value={form.fechaFactura} onChange={(e) => poner({ fechaFactura: e.target.value })} />
          </Campo>
        </>
      )}
      <Campo etiqueta={documento ? "Fecha" : "Fecha de registro"} id="fcp_fecha"><input id="fcp_fecha" type="date" disabled={fijo} value={form.fecha} onChange={(e) => poner({ fecha: e.target.value, ...(documento && { fechaFactura: e.target.value }) })} /></Campo>
      {!documento && <Campo etiqueta="Fecha de operación" id="fcp_operacion"><input id="fcp_operacion" type="date" disabled={fijo} value={form.fechaOperacion} onChange={(e) => poner({ fechaOperacion: e.target.value })} /></Campo>}
      <Campo etiqueta="Forma de pago" id="fcp_pago">
        <SelectorMaestro id="fcp_pago" valor={form.formaPagoId} opciones={conElSuyo(maestros.formasPago, formaPago?.id, formaPago?.nombre)} onCambio={(formaPagoId) => poner({ formaPagoId, plazos: null })} vacioTexto={laDelProveedor(formaPagoProveedor)} />
      </Campo>
      {!fijo && <CampoDivisa form={form} poner={poner} maestros={maestros} divisa={divisa} />}
      <CampoCentro form={form} poner={poner} maestros={maestros} />
      {serie}
      {sinFicha && <Campo etiqueta="NIF del proveedor" id="fcp_nif"><input id="fcp_nif" className="mono" maxLength={20} value={form.proveedorNif} onChange={(e) => poner({ proveedorNif: e.target.value })} /></Campo>}
      {documento && <Campo etiqueta="Lugar de la operación" id="fcp_lugar" ancho={4}><input id="fcp_lugar" maxLength={200} disabled={fijo} value={form.lugarOperacion} onChange={(e) => poner({ lugarOperacion: e.target.value })} /></Campo>}
      <Campo etiqueta="Concepto" id="fcp_concepto" ancho={4}><input id="fcp_concepto" maxLength={300} disabled={fijo} placeholder="Automático" value={form.concepto} onChange={(e) => poner({ concepto: e.target.value })} /></Campo>
    </div>
  );
}

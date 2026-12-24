import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import type { DuenoPrecios } from "../lib/preciosEspeciales";
import type { Cliente } from "../lib/tipos";
import type { TipoTercero } from "../lib/tiposTercero";
import { BuscadorCliente } from "./BuscadorCliente";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";

/** Copia a un cliente o a un tipo de cliente lo que tiene otro: sus precios especiales, sus referencias. */
export function CopiarDeOtro({ dueno, titulo, nota, copiar, onCopiado, onCerrar }: {
  dueno: DuenoPrecios;
  titulo: string;
  /** Qué se copia y qué se queda como está. */
  nota: string;
  /** Lo copia y dice cómo ha ido. */
  copiar: (de: { deClienteId: string } | { deTipoClienteId: string }, nombre: string) => Promise<string>;
  onCopiado: (mensaje: string) => void;
  onCerrar: () => void;
}) {
  const [de, setDe] = useState<"cliente" | "tipo">(dueno.clienteId ? "cliente" : "tipo");
  const [cliente, setCliente] = useState<Cliente | null>(null);
  const [tipoId, setTipoId] = useState("");
  const [tipos, setTipos] = useState<TipoTercero[]>([]);
  useEffect(() => {
    api.get<TipoTercero[]>("/tipos-tercero?ambito=Cliente").then((l) => setTipos(Array.isArray(l) ? l : [])).catch(() => setTipos([]));
  }, []);
  async function guardar() {
    if (de === "cliente") {
      if (!cliente) throw new Error("Selecciona el cliente.");
      onCopiado(await copiar({ deClienteId: cliente.id }, cliente.nombre));
      return;
    }
    if (!tipoId) throw new Error("Selecciona el tipo de cliente.");
    onCopiado(await copiar({ deTipoClienteId: tipoId }, tipos.find((t) => t.id === tipoId)?.nombre ?? ""));
  }
  return (
    <Modal titulo={titulo} ancho={620} textoGuardar="Copiar" onGuardar={guardar} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Copiar de" id="pc_de" ancho={2}>
          <select id="pc_de" value={de} onChange={(e) => setDe(e.target.value as "cliente" | "tipo")}>
            <option value="cliente">Un cliente</option>
            <option value="tipo">Un tipo de cliente</option>
          </select>
        </Campo>
        {de === "cliente" ? (
          <Campo etiqueta="Cliente" id="pc_cliente" ancho={4}>
            {cliente ? (
              <div className="elegido">
                <span><span className="mono">{cliente.codigo}</span> {cliente.nombre}</span>
                <button type="button" className="enlace" onClick={() => setCliente(null)}>Cambiar</button>
              </div>
            ) : <BuscadorCliente id="pc_cliente" autoFocus onElegir={setCliente} />}
          </Campo>
        ) : (
          <Campo etiqueta="Tipo de cliente" id="pc_tipo" ancho={4}>
            <select id="pc_tipo" value={tipoId} onChange={(e) => setTipoId(e.target.value)}>
              <option value="">Selecciona tipo</option>
              {tipos.filter((t) => t.id !== dueno.tipoClienteId).map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
            </select>
          </Campo>
        )}
        <p className="nota-campo nota-fila">{nota}</p>
      </div>
    </Modal>
  );
}

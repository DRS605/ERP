import { useCallback, useEffect, useMemo, useState } from "react";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { AMBITOS_CARGO, type CargoDefecto } from "../lib/cargosDefecto";
import { BASES_CARGO, cuantoEs, cuerpoDetalle, DESTINOS_CARGO, REPARTOS_CARGO, vaEnLaMercancia } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import { usePorId } from "../lib/porId";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import type { Cliente } from "../lib/tipos";
import { useToast } from "../lib/toast";
import { FichaCargoDefecto } from "./FichaCargoDefecto";

const nombreDe = <T,>(lista: { valor: T; nombre: string }[], valor: T) => lista.find((x) => x.valor === valor)?.nombre ?? "";
/** Lo que hay que saber además de cuánto es: cómo se reparte, sobre qué se calcula o con qué IVA va. */
const detalle = (c: CargoDefecto) => [c.calculo === "Importe" && vaEnLaMercancia(c) && nombreDe(REPARTOS_CARGO, c.reparto), c.calculo === "Porcentaje" && nombreDe(BASES_CARGO, c.base), c.destino === "Aparte" && c.codigoIva].filter(Boolean).join(", ");

/** Los cargos y abonos que la empresa aplica siempre, y los que guarda para elegirlos: portes, seguro, envases, comisión, descuento de campaña… */
export function CargosDefecto() {
  const toast = useToast();
  const [cargos, setCargos] = useState<CargoDefecto[] | null>(null);
  const [error, setError] = useState("");
  const [verInactivos, setVerInactivos] = useState(false);
  const cargar = useCallback(() => {
    api.get<CargoDefecto[]>("/parametros/cargos-defecto").then((l) => setCargos(Array.isArray(l) ? l : [])).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(cargos, { cargar: (id) => api.get<CargoDefecto>(`/parametros/cargos-defecto/${id}`), alFallar: (m) => toast(m, "err") });
  const clientes = usePorId<Cliente>((cargos ?? []).map((c) => c.clienteDestinoId ?? ""), (id) => `/clientes/${id}`);

  const inactivos = (cargos ?? []).filter((c) => !c.activo).length;
  const visibles = useMemo(() => (cargos ?? []).filter((c) => verInactivos || c.activo), [cargos, verInactivos]);
  const aQuien = (c: CargoDefecto) => (c.ambito === "TipoCliente" ? `A los de tipo ${c.tipoClienteDestino}` : c.ambito === "Cliente" ? `A ${clientes.get(c.clienteDestinoId ?? "")?.nombre ?? "un cliente"}` : nombreDe(AMBITOS_CARGO, c.ambito));
  const columnas: Columna<CargoDefecto>[] = [
    { clave: "orden", titulo: "Orden", numerica: true, valor: (c) => c.orden, render: (c) => c.orden },
    { clave: "concepto", titulo: "Concepto", valor: (c) => c.concepto, render: (c) => <><strong>{c.concepto}</strong>{!c.activo && <span className="pill err marca-baja">Desactivado</span>}</> },
    { clave: "tipo", titulo: "Suma o resta", filtro: "opciones", valor: (c) => (c.esAbono ? "Abono" : "Cargo"), render: (c) => (c.esAbono ? "Abono" : "Cargo") },
    { clave: "cuanto", titulo: "Cuánto", numerica: true, valor: (c) => (c.esAbono ? -c.valor : c.valor), render: (c) => cuantoEs(c) },
    { clave: "destino", titulo: "A dónde va", filtro: "opciones", valor: (c) => nombreDe(DESTINOS_CARGO, c.destino), render: (c) => nombreDe(DESTINOS_CARGO, c.destino) },
    { clave: "detalle", titulo: "Reparto, base o impuesto", valor: detalle, render: detalle },
    { clave: "quien", titulo: "Se aplica", valor: aQuien, render: aQuien },
    ...(visibles.some((c) => c.acreedorId) ? [{ clave: "acreedor", titulo: "Se le paga a", valor: (c: CargoDefecto) => c.acreedorNombre ?? "", render: (c: CargoDefecto) => c.acreedorNombre ?? "" }] : []),
    ...(visibles.some((c) => cuerpoDetalle(c).cuenta) ? [{ clave: "cuenta", titulo: "Cuenta", valor: (c: CargoDefecto) => cuerpoDetalle(c).cuenta ?? "", render: (c: CargoDefecto) => <span className="mono">{cuerpoDetalle(c).cuenta}</span> }] : []),
  ];
  const tabla = useTabla(columnas, visibles);
  return (
    <>
      <RutaFicha base="/cargos-abonos" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaCargoDefecto key={ficha.apertura} cargo={ficha.registro} pestana={ficha.consulta.get("pestana") ?? undefined} onCerrar={cerrar} onCambio={cargar}
            onGuardado={(_, mensaje) => { cerrar(); toast(mensaje, "ok"); cargar(); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Cargos y abonos</h1>
            <div className="acciones-lista">
              {(inactivos > 0 || verInactivos) && (
                <button type="button" className={verInactivos ? "btn small ghost" : "btn small secondary"} aria-pressed={verInactivos} onClick={() => setVerInactivos((v) => !v)}>
                  {verInactivos ? "Mostrando desactivados" : "Incluir desactivados"} <span className="cuenta">{inactivos}</span>
                </button>
              )}
              <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nuevo cargo o abono</button>
            </div>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {cargos === null && !error && <p className="muted">Cargando…</p>}
          {cargos && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["cargo o abono", "cargos y abonos"]} exportarComo="cargos-abonos" claveFila={(c) => c.id} onFila={(c) => abrir(c)}
                vacio="No hay ninguno guardado. En cada documento se pueden añadir los que hagan falta." />
            </div>
          )}
        </div>
      )}
    </>
  );
}

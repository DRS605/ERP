import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Cuenta {
  id: string;
  alias: string;
  iban: string;
  bic: string | null;
  banco: string | null;
  predeterminada: boolean;
  activa: boolean;
  saldoActual: number;
}
interface Form {
  alias: string;
  iban: string;
  bic: string;
  banco: string;
}
const vacio: Form = { alias: "", iban: "", bic: "", banco: "" };
const RUTA = "/tesoreria/cuentas-bancarias";

export function CuentasBancarias() {
  const toast = useToast();
  const [cuentas, setCuentas] = useState<Cuenta[] | null>(null);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<Cuenta | null>(null);
  const [abierto, setAbierto] = useState(false);
  const [form, setForm] = useState<Form>(vacio);

  const cargar = useCallback(() => {
    api.get<Cuenta[]>(RUTA).then(setCuentas).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirNuevo() {
    setForm(vacio);
    setEditando(null);
    setAbierto(true);
  }
  function abrirEdicion(c: Cuenta) {
    setForm({ alias: c.alias, iban: c.iban, bic: c.bic ?? "", banco: c.banco ?? "" });
    setEditando(c);
    setAbierto(true);
  }
  async function guardar() {
    const cuerpo = { alias: form.alias.trim(), iban: form.iban.trim(), bic: form.bic.trim() || null, banco: form.banco.trim() || null };
    if (editando) await api.put(`${RUTA}/${editando.id}`, cuerpo);
    else await api.post(RUTA, cuerpo);
    setAbierto(false);
    toast("Cuenta guardada.", "ok");
    cargar();
  }
  async function predeterminada() {
    if (!editando) return;
    try {
      await api.post(`${RUTA}/${editando.id}/predeterminada`, {});
      setAbierto(false);
      toast("Cuenta marcada como predeterminada.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo.", "err");
    }
  }
  async function ajustarSaldo() {
    if (!editando) return;
    const txt = window.prompt("Nuevo saldo de la cuenta (€):", String(editando.saldoActual));
    if (txt == null) return;
    try {
      await api.put(`${RUTA}/${editando.id}/saldo`, { saldo: Number(txt) || 0 });
      setAbierto(false);
      toast("Saldo actualizado.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo actualizar el saldo.", "err");
    }
  }
  async function eliminar() {
    if (!editando || !window.confirm(`¿Eliminar la cuenta «${editando.alias}»?`)) return;
    try {
      await api.del(`${RUTA}/${editando.id}`);
      setAbierto(false);
      toast("Cuenta eliminada.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo eliminar.", "err");
    }
  }

  const columnas: Columna<Cuenta>[] = [
    { clave: "alias", titulo: "Alias", render: (c) => (<span><strong>{c.alias}</strong>{c.predeterminada && <span className="pill ok" style={{ marginLeft: 8 }}>Predeterminada</span>}</span>) },
    { clave: "iban", titulo: "IBAN", render: (c) => <span className="mono muted">{c.iban}</span> },
    { clave: "banco", titulo: "Banco", render: (c) => c.banco ?? <span className="muted">—</span> },
    { clave: "saldo", titulo: "Saldo", numerica: true, render: (c) => <strong>{eur(c.saldoActual)}</strong> },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Cuentas bancarias</h1>
        <button className="btn small" onClick={abrirNuevo}>+ Nueva cuenta</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {cuentas === null && !error && <p className="muted">Cargando…</p>}
      {cuentas && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={cuentas} claveFila={(c) => c.id} onFila={abrirEdicion} vacio="Aún no hay cuentas bancarias." />
        </div>
      )}

      {abierto && (
        <Modal titulo={editando ? `Editar ${editando.alias}` : "Nueva cuenta bancaria"} onGuardar={guardar} onCerrar={() => setAbierto(false)}>
          <label htmlFor="cb_alias">Alias</label>
          <input id="cb_alias" value={form.alias} onChange={(e) => setForm({ ...form, alias: e.target.value })} placeholder="p. ej. Cuenta principal" />
          <label htmlFor="cb_iban">IBAN</label>
          <input id="cb_iban" className="mono" value={form.iban} onChange={(e) => setForm({ ...form, iban: e.target.value })} placeholder="ES00 0000 0000 0000 0000 0000" />
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="cb_bic">BIC / SWIFT</label>
              <input id="cb_bic" value={form.bic} onChange={(e) => setForm({ ...form, bic: e.target.value })} placeholder="Opcional" />
            </div>
            <div>
              <label htmlFor="cb_banco">Banco</label>
              <input id="cb_banco" value={form.banco} onChange={(e) => setForm({ ...form, banco: e.target.value })} placeholder="Opcional" />
            </div>
          </div>
          {editando && (
            <div style={{ display: "flex", gap: 8, marginTop: 18, flexWrap: "wrap", justifyContent: "flex-end" }}>
              <button type="button" className="btn small secondary" onClick={eliminar} style={{ color: "var(--neg)" }}>Eliminar</button>
              <button type="button" className="btn small secondary" onClick={ajustarSaldo}>Ajustar saldo</button>
              {!editando.predeterminada && <button type="button" className="btn small secondary" onClick={predeterminada}>Hacer predeterminada</button>}
            </div>
          )}
        </Modal>
      )}
    </div>
  );
}

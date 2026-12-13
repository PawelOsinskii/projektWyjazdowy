# Bezpiecznik kosztów: po przekroczeniu budżetu (powiadomienie z Pub/Sub) odłącza konto rozliczeniowe od projektu,
# czyli zatrzymuje wszystkie płatne usługi. Na podstawie oficjalnego przykładu Google
# (https://docs.cloud.google.com/billing/docs/how-to/disable-billing-with-notifications).
# Dopóki zmienna SIMULATE nie jest ustawiona na "false", tylko zapisuje w logach, co by zrobił.

import base64
import json
import os
import urllib.request

import functions_framework
from cloudevents.http.event import CloudEvent
from google.api_core import exceptions
from google.cloud import billing_v1

billing_client = billing_v1.CloudBillingClient()


def project_id() -> str:
    pid = os.getenv("GOOGLE_CLOUD_PROJECT")
    if pid:
        return pid
    req = urllib.request.Request("http://metadata.google.internal/computeMetadata/v1/project/project-id")
    req.add_header("Metadata-Flavor", "Google")
    return urllib.request.urlopen(req).read().decode()


@functions_framework.cloud_event
def stop_billing(cloud_event: CloudEvent) -> None:
    simulate = os.getenv("SIMULATE", "true").lower() != "false"
    name = f"projects/{project_id()}"
    data = json.loads(base64.b64decode(cloud_event.data["message"]["data"]).decode("utf-8"))
    cost, budget = data["costAmount"], data["budgetAmount"]
    print(f"Koszt: {cost} Budżet: {budget}")
    if cost <= budget:
        print("W budżecie – nic nie robię.")
        return
    try:
        if not billing_client.get_project_billing_info(name=name).billing_enabled:
            print("Płatności już są odłączone.")
            return
    except Exception as e:  # nie wiadomo – zakładamy, że są włączone
        print(f"Nie udało się sprawdzić płatności: {e}")
    if simulate:
        print(f"SYMULACJA: odłączyłbym płatności od {name}.")
        return
    try:
        billing_client.update_project_billing_info(
            name=name, project_billing_info=billing_v1.ProjectBillingInfo(billing_account_name=""))
        print(f"Płatności odłączone od {name}.")
    except exceptions.PermissionDenied:
        print("Brak uprawnień do odłączenia płatności – nadaj kontu funkcji rolę Billing Account Administrator.")

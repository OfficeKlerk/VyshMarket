"""Run the main VyshMarket scenario against the local Compose stack."""

import base64
import json
import os
import time
import urllib.error
import urllib.request
import uuid
from concurrent.futures import ThreadPoolExecutor
from decimal import Decimal


GATEWAY = os.getenv("VYSHMARKET_URL", "http://127.0.0.1:5186")
RABBIT_API = os.getenv("RABBIT_API_URL", "http://127.0.0.1:15672")
RABBIT_USER = os.getenv("RABBIT_USER", "vyshmarket")
RABBIT_PASSWORD = os.getenv("RABBIT_PASSWORD", "vyshmarket-dev")


def request(method, path, body=None, headers=None, base=GATEWAY):
    data = json.dumps(body).encode() if body is not None else None
    all_headers = {"Content-Type": "application/json", **(headers or {})}
    req = urllib.request.Request(base + path, data=data, headers=all_headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=10) as response:
            raw = response.read()
            return response.status, json.loads(raw, parse_float=Decimal) if raw else None
    except urllib.error.HTTPError as error:
        raw = error.read()
        return error.code, json.loads(raw, parse_float=Decimal) if raw else None


def expect(actual, expected, description):
    if actual != expected:
        raise AssertionError(f"{description}: expected {expected!r}, got {actual!r}")


def create_account_with_balance(amount):
    user_id = str(uuid.uuid4())
    status, _ = request("POST", "/accounts", {"userId": user_id})
    expect(status, 201, "create account")
    status, _ = request("POST", f"/accounts/{user_id}/deposit", {"amount": amount})
    expect(status, 200, "deposit")
    return user_id


def balance(user_id):
    status, account = request("GET", f"/accounts/{user_id}")
    expect(status, 200, "get account")
    return Decimal(str(account["balance"]))


def create_order(user_id, amount):
    status, response = request("POST", "/orders", {
        "userId": user_id,
        "amount": amount,
        "description": "Smoke test order",
    })
    expect(status, 201, "create order")
    return response["orderId"]


def wait_for_status(user_id, order_id, expected):
    deadline = time.monotonic() + 30
    while time.monotonic() < deadline:
        status, response = request("GET", f"/orders/{order_id}?userId={user_id}")
        expect(status, 200, "get order status")
        if response["status"] == expected:
            return
        if response["status"] != "New":
            raise AssertionError(f"order {order_id}: expected {expected}, got {response['status']}")
        time.sleep(0.25)
    raise AssertionError(f"order {order_id} did not reach {expected}")


def rabbit_headers():
    token = base64.b64encode(f"{RABBIT_USER}:{RABBIT_PASSWORD}".encode()).decode()
    return {"Authorization": f"Basic {token}"}


def ack_count():
    status, queue = request(
        "GET", "/api/queues/%2F/payment-requests", headers=rabbit_headers(), base=RABBIT_API
    )
    expect(status, 200, "get RabbitMQ queue")
    return queue.get("message_stats", {}).get("ack", 0)


def publish_duplicate(order_id, user_id, amount):
    event = {
        "MessageId": str(uuid.uuid4()),
        "OrderId": order_id,
        "UserId": user_id,
        "Amount": amount,
    }
    status, response = request(
        "POST",
        "/api/exchanges/%2F/amq.default/publish",
        {
            "properties": {"message_id": event["MessageId"], "delivery_mode": 2},
            "routing_key": "payment-requests",
            "payload": json.dumps(event),
            "payload_encoding": "string",
        },
        headers=rabbit_headers(),
        base=RABBIT_API,
    )
    expect(status, 200, "publish duplicate event")
    expect(response["routed"], True, "route duplicate event")


def wait_for_ack(previous):
    deadline = time.monotonic() + 15
    while time.monotonic() < deadline:
        if ack_count() > previous:
            return
        time.sleep(0.25)
    raise AssertionError("duplicate event was not acknowledged")


def main():
    user_id = create_account_with_balance(100)
    status, _ = request("POST", f"/accounts/{user_id}/deposit", {"amount": 0.001})
    expect(status, 400, "reject fractional cent deposit")
    status, _ = request("POST", "/orders", {
        "userId": user_id,
        "amount": 0.001,
        "description": "Invalid amount",
    })
    expect(status, 400, "reject fractional cent order")
    expect(balance(user_id), Decimal("100"), "balance after invalid amounts")
    print("PASS: amounts finer than one cent are rejected")

    status, _ = request("POST", f"/accounts/{user_id}/deposit", {"amount": 10000000000000000})
    expect(status, 400, "reject deposit beyond numeric(18,2)")
    status, _ = request("POST", "/orders", {
        "userId": user_id,
        "amount": 10000000000000000,
        "description": "Oversized order",
    })
    expect(status, 400, "reject order beyond numeric(18,2)")
    limit_user = create_account_with_balance(9999999999999999)
    status, _ = request("POST", f"/accounts/{limit_user}/deposit", {"amount": 1})
    expect(status, 400, "reject balance overflow")
    expect(balance(limit_user), Decimal("9999999999999999"), "balance after rejected overflow")
    print("PASS: numeric(18,2) limits are enforced")

    order_id = create_order(user_id, 80)
    wait_for_status(user_id, order_id, "Finished")
    expect(balance(user_id), Decimal("20"), "balance after successful payment")
    print("PASS: successful payment")

    previous_ack = ack_count()
    publish_duplicate(order_id, user_id, 80)
    wait_for_ack(previous_ack)
    expect(balance(user_id), Decimal("20"), "balance after duplicate payment request")
    print("PASS: duplicate request does not charge twice")

    failed_order = create_order(user_id, 30)
    wait_for_status(user_id, failed_order, "Cancelled")
    expect(balance(user_id), Decimal("20"), "balance after failed payment")
    print("PASS: insufficient balance cancels order")

    concurrent_user = create_account_with_balance(100)
    with ThreadPoolExecutor(max_workers=2) as pool:
        orders = list(pool.map(lambda _: create_order(concurrent_user, 80), range(2)))
    deadline = time.monotonic() + 30
    statuses = []
    while time.monotonic() < deadline:
        statuses = []
        for current_order in orders:
            status, response = request("GET", f"/orders/{current_order}?userId={concurrent_user}")
            expect(status, 200, "get concurrent order")
            statuses.append(response["status"])
        if "New" not in statuses:
            break
        time.sleep(0.25)
    expect(sorted(statuses), ["Cancelled", "Finished"], "concurrent order results")
    expect(balance(concurrent_user), Decimal("20"), "balance after concurrent orders")
    print("PASS: concurrent orders preserve balance")


if __name__ == "__main__":
    main()

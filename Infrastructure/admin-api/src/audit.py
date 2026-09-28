from validation import decode_cursor, encode_cursor, json_compatible


GLOBAL_CURSOR_FIELDS = {"pk", "sk"}
ACTOR_CURSOR_FIELDS = {"pk", "sk", "gsiActorPk", "gsiActorSk"}


class AuditReader:
    def __init__(self, audit_table):
        self.audit_table = audit_table

    def list_events(self, limit, cursor=None, actor_sub=None):
        if actor_sub:
            arguments = {
                "IndexName": "ActorAudit",
                "KeyConditionExpression": "gsiActorPk = :actor",
                "ExpressionAttributeValues": {":actor": f"ACTOR#{actor_sub}"},
            }
        else:
            arguments = {
                "KeyConditionExpression": "pk = :pk",
                "ExpressionAttributeValues": {":pk": "GLOBAL"},
            }
        arguments.update({"ScanIndexForward": False, "Limit": limit})
        cursor_fields = ACTOR_CURSOR_FIELDS if actor_sub else GLOBAL_CURSOR_FIELDS
        start_key = decode_cursor(
            cursor,
            required_fields=cursor_fields,
            allowed_fields=cursor_fields,
        )
        if start_key:
            arguments["ExclusiveStartKey"] = start_key
        page = self.audit_table.query(**arguments)
        return {
            "items": [self._projection(item) for item in page.get("Items", [])],
            "nextCursor": encode_cursor(page.get("LastEvaluatedKey")),
        }

    @staticmethod
    def _projection(item):
        fields = (
            "eventId", "eventType", "actorSub", "actorUsername", "requestId",
            "target", "reason", "before", "after", "createdAt",
        )
        return {
            field: json_compatible(item[field])
            for field in fields
            if field in item
        }

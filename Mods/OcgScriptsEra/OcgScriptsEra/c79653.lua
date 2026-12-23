--百鬼羅刹之罪宝綱 (Goblin Riders' Sinful Spoils Reins)
function c79653.initial_effect(c)
	--① Activate (HOPT): target 1 female Xyz you control; send 1 Goblin monster from Deck to GY and equip this to it
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOGRAVE+CATEGORY_EQUIP)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_CONTINUOUS_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,79653+EFFECT_COUNT_CODE_OATH)
	e1:SetTarget(c79653.target)
	e1:SetOperation(c79653.operation)
	c:RegisterEffect(e1)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetCode(EFFECT_EQUIP_LIMIT)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e0:SetValue(c79653.eqlimit)
	c:RegisterEffect(e0)
	--② If a Goblin card(s) you control would be destroyed by battle/effect, detach 1 from equipped monster instead
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EFFECT_DESTROY_REPLACE)
	e2:SetRange(LOCATION_SZONE)
	e2:SetTarget(c79653.reptg)
	e2:SetValue(c79653.repval)
	e2:SetOperation(c79653.repop)
	c:RegisterEffect(e2)
	--③ In GY (HOPT): detach 1 from a female Xyz on either field, return this card to hand
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_TOHAND)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetCountLimit(1,79653+100)
	e3:SetCost(c79653.thcost)
	e3:SetTarget(c79653.thtg)
	e3:SetOperation(c79653.thop)
	c:RegisterEffect(e3)
	--G1: End Phase reaction (JP L280-285)
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_SZONE)
	e4:SetCountLimit(1)
	e4:SetOperation(c79653.reactop)
	c:RegisterEffect(e4)
end
function c79653.eqlimit(e,c)
	return c:IsType(TYPE_XYZ) and Era.IsFemale(c)
end
function c79653.eqfilter(c)
	return c:IsFaceup() and c:IsType(TYPE_XYZ) and Era.IsFemale(c)
end
function c79653.tgfilter(c)
	return Era.IsGoblin(c) and c:IsType(TYPE_MONSTER) and c:IsAbleToGrave()
end
function c79653.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_MZONE) and c79653.eqfilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(c79653.eqfilter,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsExistingMatchingCard(c79653.tgfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	Duel.SelectTarget(tp,c79653.eqfilter,tp,LOCATION_MZONE,0,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,0,0)
end
function c79653.operation(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,c79653.tgfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 and Duel.SendtoGrave(g,REASON_EFFECT)>0 and c:IsRelateToEffect(e) and tc and tc:IsRelateToEffect(e) and tc:IsFaceup() then
		Duel.Equip(tp,c,tc)
		Era.Trigger(c,"rope",tc,0,Era.GoblinDoer(tp,c))
	end
end
function c79653.repfilter(c,tp)
	return c:IsFaceup() and c:IsControler(tp) and c:IsOnField() and Era.IsGoblin(c)
		and c:IsReason(REASON_BATTLE+REASON_EFFECT) and not c:IsReason(REASON_REPLACE)
end
function c79653.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local ec=e:GetHandler():GetEquipTarget()
	if chk==0 then return ec and ec:CheckRemoveOverlayCard(tp,1,REASON_EFFECT)
		and eg:IsExists(c79653.repfilter,1,nil,tp) end
	return Duel.SelectEffectYesNo(tp,e:GetHandler(),96)
end
function c79653.repval(e,c)
	return c79653.repfilter(c,e:GetHandlerPlayer())
end
function c79653.repop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local ec=c:GetEquipTarget()
	if ec then
		ec:RemoveOverlayCard(tp,1,1,REASON_EFFECT)
		Era.Trigger(c,"shield",ec)
	end
end
function c79653.rmfilter(c,tp)
	return c:IsFaceup() and c:IsType(TYPE_XYZ) and Era.IsFemale(c) and c:CheckRemoveOverlayCard(tp,1,REASON_COST)
end
function c79653.thcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c79653.rmfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DEATTACHFROM)
	local g=Duel.SelectMatchingCard(tp,c79653.rmfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil,tp)
	local tc=g:GetFirst()
	e:SetLabelObject(tc)
	tc:RemoveOverlayCard(tp,1,1,REASON_COST)
end
function c79653.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToHand() end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,e:GetHandler(),1,0,0)
end
function c79653.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=e:GetLabelObject()
	if c:IsRelateToEffect(e) then
		Duel.SendtoHand(c,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,c)
		if tc then Era.Trigger(c,"recover",tc) end
	end
end
function c79653.reactop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local ec=c:GetEquipTarget()
	if ec then
		Era.Trigger(c,"reaction",ec)
	end
end

--惑乱魔の狩猟園 / Wakuranma Hunting Ground
local s,id=GetID()
local SET_WAKURANMA=SET_WAKURANMA or 0xe7b
function s.initial_effect(c)
	c:SetUniqueOnField(1,0,id)
	--① Activate & optional search Wakuranma monster
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② Wakuranma monsters unaffected by opponent's Trap effects
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_IMMUNE_EFFECT)
	e2:SetRange(LOCATION_FZONE)
	e2:SetTargetRange(LOCATION_MZONE,0)
	e2:SetTarget(s.immtg)
	e2:SetValue(s.immval)
	c:RegisterEffect(e2)
	--③ End Phase: stamp all own Wakuranma marks onto 1 opponent monster; if 4+, attach to Wakuranma Xyz
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,0))
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_FZONE)
	e3:SetCountLimit(1,id+100)
	e3:SetTarget(s.eptg)
	e3:SetOperation(s.epop)
	c:RegisterEffect(e3)
end
function s.thfilter(c)
	return c:IsSetCard(SET_WAKURANMA) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	local g=Duel.GetMatchingGroup(s.thfilter,tp,LOCATION_DECK,0,nil)
	if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local sg=g:Select(tp,1,1,nil)
		Duel.SendtoHand(sg,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,sg)
	end
end
function s.immtg(e,c)
	return c:IsFaceup() and c:IsSetCard(SET_WAKURANMA)
end
function s.wakfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_WAKURANMA)
end
function s.immval(e,te)
	return te:IsActiveType(TYPE_TRAP) and te:GetOwnerPlayer()~=e:GetHandlerPlayer()
end
function s.xyzfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_WAKURANMA) and c:IsType(TYPE_XYZ)
end
function s.eptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.xyzfilter,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
end
function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local tc=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
	if not tc then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local xyz=Duel.SelectMatchingCard(tp,s.xyzfilter,tp,LOCATION_MZONE,0,1,1,nil):GetFirst()
	if not xyz then return end
	local wg=Duel.GetMatchingGroup(s.wakfilter,tp,LOCATION_MZONE,0,nil)
	for wc in aux.Next(wg) do
		Era.Wakuranma.AddFromCard(tc,wc)
	end
	local wcnt=#wg>=2 and 2 or 1
	if Era.IsGendered(tc) then
		Era.Trigger(c,"hunt_mark",tc,wcnt,xyz,tp)
	end
	if Era.Wakuranma.Count(tc)>=4 and not tc:IsImmuneToEffect(e)
		and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		if Era.IsGendered(tc) then
			Era.Trigger(c,"hunt_jar",tc,0,xyz,tp)
		end
		local og=tc:GetOverlayGroup()
		if #og>0 then Duel.SendtoGrave(og,REASON_RULE) end
		Duel.Overlay(xyz,Group.FromCards(tc))
	end
end

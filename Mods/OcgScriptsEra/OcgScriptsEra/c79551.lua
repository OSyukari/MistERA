-- Negustar Contact
local s,id=GetID()
function s.initial_effect(c)
	local activate=Effect.CreateEffect(c)
	activate:SetType(EFFECT_TYPE_ACTIVATE)
	activate:SetCode(EVENT_FREE_CHAIN)
	c:RegisterEffect(activate)
	local search=Effect.CreateEffect(c)
	search:SetType(EFFECT_TYPE_IGNITION)
	search:SetRange(LOCATION_SZONE)
	search:SetCategory(CATEGORY_DESTROY+CATEGORY_TOHAND+CATEGORY_SEARCH)
	search:SetCountLimit(3,id)
	search:SetTarget(s.target)
	search:SetOperation(s.search)
	c:RegisterEffect(search)
	local protect=Effect.CreateEffect(c)
	protect:SetType(EFFECT_TYPE_FIELD)
	protect:SetRange(LOCATION_SZONE)
	protect:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
	protect:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	protect:SetTarget(s.protected)
	protect:SetValue(1)
	c:RegisterEffect(protect)
	local reduce=Effect.CreateEffect(c)
	reduce:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	reduce:SetRange(LOCATION_SZONE)
	reduce:SetCode(EVENT_PRE_BATTLE_DAMAGE)
	reduce:SetOperation(s.prevent)
	c:RegisterEffect(reduce)
	local direct=reduce:Clone()
	direct:SetCode(EVENT_PRE_DAMAGE_CALCULATE)
	direct:SetOperation(s.direct)
	c:RegisterEffect(direct)
end
function s.filter(tc)
	return tc:IsSetCard(SET_ANUSPHERE) and tc:IsAbleToHand()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDestructable,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,nil,1,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.search(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local tc=Duel.SelectMatchingCard(tp,Card.IsDestructable,tp,LOCATION_MZONE,0,1,1,nil):GetFirst()
	if not tc or Duel.Destroy(tc,REASON_EFFECT)==0 then return end
	Duel.BreakEffect()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then Duel.ConfirmCards(1-tp,g) end
end
function s.powered(tc,tp)
	return tc and tc:IsControler(tp) and tc:IsFaceup() and tc:IsSetCard(SET_NEGUSTAR)
		and (tc:GetOverlayCount()>0 or tc:GetEquipGroup():IsExists(Card.IsSetCard,1,nil,SET_ANUSPHERE))
end
function s.protected(e,tc)
	local tp=e:GetHandlerPlayer()
	return s.powered(tc,tp) or s.powered(tc:GetBattleTarget(),tp)
end
function s.battle(c,tc,other)
	if other then
		if Era.Gender(other)==ERA_GENDER_FEMALE then Era.Trigger(c,"battle",other,300,other)
		else Era.Trigger(c,"battle_self",tc,300,tc) end
	else
		local code=Era.DuelistCode(1-c:GetControler())
		if code<=0 then return end
		if EraGenderTable and EraGenderTable[code]==ERA_GENDER_FEMALE then Era.Trigger(c,"battle_opponent",nil,300,c)
		else Era.Trigger(c,"battle_self",tc,300,tc) end
	end
end
function s.prevent(e,tp,eg,ep)
	local tc=Duel.GetAttacker()
	if not tc then return end
	if tc:IsControler(1-tp) then tc=Duel.GetAttackTarget() end
	if not s.powered(tc,tp) then return end
	local amount=Duel.GetBattleDamage(ep)
	if amount<=0 then return end
	Duel.ChangeBattleDamage(ep,0)
	local other=tc:GetBattleTarget()
	if other then s.battle(e:GetHandler(),tc,other) end
	Duel.Recover(tp,amount,REASON_EFFECT)
end
function s.direct(e,tp)
	local tc=Duel.GetAttacker()
	if Duel.GetAttackTarget() or not s.powered(tc,tp) or tc:GetFlagEffect(id)>0 then return end
	tc:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_DAMAGE,0,1)
	s.battle(e:GetHandler(),tc,nil)
	Duel.Damage(1-tp,2000,REASON_EFFECT)
end

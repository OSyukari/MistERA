--獣騎士アトリィザード (Beast Knight Atriisade)
local s,id,o=GetID()
function s.initial_effect(c)
	aux.AddXyzProcedure(c,aux.FilterBoolFunction(Card.IsSetCard,SET_CENTURION),12,2)
	c:EnableReviveLimit()
	c:SetSPSummonOnce(id)
	--① Continuous: aroused while opponent controls a face-up male monster
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetCode(EFFECT_ERA_AROUSED)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCondition(s.arcon)
	c:RegisterEffect(e1)
	Era.ContinuousTouch(c,e1)
	Era.BeastKnightReaction(c,s.arcon)
	--② Start of your Battle Phase while aroused: double ATK and add attacks equal to Xyz Material count until End Phase
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_ATKCHANGE)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_BATTLE_START)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1)
	e2:SetCondition(s.bpcon)
	e2:SetOperation(s.bpop)
	c:RegisterEffect(e2)
	--③ Destruction replacement: detach 1 material instead
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e3:SetCode(EFFECT_DESTROY_REPLACE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetRange(LOCATION_MZONE)
	e3:SetTarget(s.reptg)
	c:RegisterEffect(e3)
end
function s.arcon(e)
	return Duel.IsExistingMatchingCard(Era.MaleFilter,e:GetHandlerPlayer(),0,LOCATION_MZONE,1,nil)
end
function s.bpcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return Duel.GetTurnPlayer()==tp and Era.IsAroused(c) and c:GetOverlayCount()>0
end
function s.bpop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsFacedown() then return end
	local ct=c:GetOverlayCount()
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_SET_ATTACK_FINAL)
	e1:SetValue(c:GetAttack()*2)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
	c:RegisterEffect(e1)
	if ct>0 then
		local e2=Effect.CreateEffect(c)
		e2:SetType(EFFECT_TYPE_SINGLE)
		e2:SetCode(EFFECT_EXTRA_ATTACK)
		e2:SetValue(ct)
		e2:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		c:RegisterEffect(e2)
	end
	Era.Trigger(c,"frenzy",c,ct,c)
end
function s.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return not c:IsReason(REASON_REPLACE) and c:IsReason(REASON_BATTLE+REASON_EFFECT)
		and c:CheckRemoveOverlayCard(tp,1,REASON_EFFECT) end
	if Duel.SelectEffectYesNo(tp,c,96) then
		-- ERB L233–291. One opening, then one pulse per material before this detach.
		local rounds=c:GetOverlayCount()
		c:RemoveOverlayCard(tp,1,1,REASON_EFFECT)
		Era.Trigger(c,"replace",c,rounds,c,tp)
		return true
	else return false end
end

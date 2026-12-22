--獣騎士プリメラビット (Beast Knight Primera)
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
	--② Quick Effect (either Main Phase): detach 2; destroy 1 opp monster. If aroused, burn original ATK & add 2 Xyz Materials
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_DESTROY+CATEGORY_DAMAGE)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_MAIN_END)
	e2:SetCondition(s.descon)
	e2:SetCost(s.descost)
	e2:SetTarget(s.destg)
	e2:SetOperation(s.desop)
	c:RegisterEffect(e2)
end
function s.arcon(e)
	return Duel.IsExistingMatchingCard(Era.MaleFilter,e:GetHandlerPlayer(),0,LOCATION_MZONE,1,nil)
end
function s.descon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return ph==PHASE_MAIN1 or ph==PHASE_MAIN2
end
function s.descost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():CheckRemoveOverlayCard(tp,2,REASON_COST) end
	e:GetHandler():RemoveOverlayCard(tp,2,2,REASON_COST)
end
function s.destg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(aux.TRUE,tp,0,LOCATION_MZONE,1,nil) end
	local g=Duel.GetMatchingGroup(aux.TRUE,tp,0,LOCATION_MZONE,nil)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.desop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local aroused=c:IsRelateToEffect(e) and Era.IsAroused(c)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectMatchingCard(tp,aux.TRUE,tp,0,LOCATION_MZONE,1,1,nil)
	local tc=g:GetFirst()
	if not tc then return end
	local atk=math.max(0,tc:GetTextAttack())
	local hasPenis=Era.HasPenis(tc)
	if Duel.Destroy(tc,REASON_EFFECT)>0 then
		if hasPenis then
			Era.Trigger(c,"milk",tc,atk,c)
		end
		if aroused then
			if atk>0 then
				Duel.Damage(1-tp,atk,REASON_EFFECT)
			end
			if c:IsRelateToEffect(e) and c:IsFaceup() then
				Era.AddXyzMaterial(c,tp,2)
			end
		end
	end
end

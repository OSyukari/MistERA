--ドラゴンメイドの夜のご褒美 (Dragonmaid's Nightly Reward)
function c79691.initial_effect(c)
	--① End Phase: detach all Xyz materials from 1 "Dragonmaid" Xyz you control; apply cumulative effects
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DAMAGE+CATEGORY_TOHAND+CATEGORY_DESTROY)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(TIMING_END_PHASE)
	e1:SetCountLimit(1,79691)
	e1:SetCondition(c79691.condition)
	e1:SetTarget(c79691.target)
	e1:SetOperation(c79691.activate)
	c:RegisterEffect(e1)
end
function c79691.condition(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetCurrentPhase()==PHASE_END
end
function c79691.xyzfilter(c,tp)
	return c:IsFaceup() and c:IsSetCard(SET_DRAGONMAID) and c:IsType(TYPE_XYZ)
		and c:GetOverlayCount()>0 and c:CheckRemoveOverlayCard(tp,1,REASON_EFFECT)
end
function c79691.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c79691.xyzfilter,tp,LOCATION_MZONE,0,1,nil,tp) end
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,300)
end
function c79691.thfilter(c)
	return c:IsCode(79691) and c:IsAbleToHand()
end
function c79691.setfilter(c)
	return c:IsSetCard(SET_DRAGONMAID) and c:IsType(TYPE_TRAP) and c:IsSSetable()
end
function c79691.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DEATTACHFROM)
	local g=Duel.SelectMatchingCard(tp,c79691.xyzfilter,tp,LOCATION_MZONE,0,1,1,nil,tp)
	local tc=g:GetFirst()
	if not tc then return end
	local ct=tc:GetOverlayCount()
	local rem=tc:RemoveOverlayCard(tp,ct,ct,REASON_EFFECT)
	if rem<=0 then return end
	Era.Trigger(c,"reward",tc,rem,tc)
	--● 1+: 300 damage per detached material
	if rem>=1 then
		Duel.Damage(1-tp,rem*300,REASON_EFFECT)
	end
	--● 2+: add 1 "Dragonmaid's Nightly Reward" from GY (or this resolving card) to hand
	if rem>=2 then
		local hg=Duel.GetMatchingGroup(aux.NecroValleyFilter(c79691.thfilter),tp,LOCATION_GRAVE,0,nil)
		if c:IsRelateToEffect(e) then
			hg:AddCard(c)
		end
		if #hg>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local sc=hg:Select(tp,1,1,nil):GetFirst()
			if sc then
				if sc==c then
					c:CancelToGrave()
				end
				Duel.SendtoHand(sc,nil,REASON_EFFECT)
				Duel.ConfirmCards(1-tp,sc)
			end
		end
	end
	--● 3+: destroy 1 card opponent controls
	if rem>=3 then
		local dg=Duel.GetMatchingGroup(aux.TRUE,tp,0,LOCATION_ONFIELD,nil)
		if #dg>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
			local sg=dg:Select(tp,1,1,nil)
			Duel.Destroy(sg,REASON_EFFECT)
		end
	end
	--● 4+: Set 1 "Dragonmaid" Trap from Deck or GY
	if rem>=4 and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
		local tg=Duel.GetMatchingGroup(aux.NecroValleyFilter(c79691.setfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,nil)
		if #tg>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
			local sg=tg:Select(tp,1,1,nil)
			Duel.SSet(tp,sg)
		end
	end
end

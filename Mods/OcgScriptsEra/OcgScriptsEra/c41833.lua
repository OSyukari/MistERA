--シャドール・ウェンディゴ (Shaddoll Wendigo - ERAOCG Original)
function c41833.initial_effect(c)
	--link summon: 1 "Shaddoll" monster (face-down "Shaddoll" monsters you control can also be used)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,aux.FilterBoolFunction(Card.IsLinkSetCard,SET_SHADDOLL),1,1)
	c:SetSPSummonOnce(41833)
	--alternative Link Summon using a face-down "Shaddoll" monster you control
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_FIELD)
	e0:SetCode(EFFECT_SPSUMMON_PROC)
	e0:SetProperty(EFFECT_FLAG_UNCOPYABLE+EFFECT_FLAG_IGNORE_IMMUNE)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetCondition(c41833.fdcon)
	e0:SetTarget(c41833.fdtg)
	e0:SetOperation(c41833.fdop)
	e0:SetValue(SUMMON_TYPE_LINK)
	c:RegisterEffect(e0)
	--① on Link Summon (HOPT): Set 1 "Shaddoll Fusion" (44394295) from Deck; lock Extra Deck to Fusion Monsters for rest of turn
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(41833,0))
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,41833)
	e1:SetCondition(c41833.setcon)
	e1:SetTarget(c41833.settg)
	e1:SetOperation(c41833.setop)
	c:RegisterEffect(e1)
	--② Main Phase (HOPT): pay 800 LP, target 1 card in your GY; banish it, then optionally add 1 banished "Shaddoll" card to hand (if added to hand, send 1 card from hand to GY)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(41833,1))
	e2:SetCategory(CATEGORY_REMOVE+CATEGORY_TOHAND+CATEGORY_TOGRAVE)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,41833+100)
	e2:SetCost(c41833.rmcost)
	e2:SetTarget(c41833.rmtg)
	e2:SetOperation(c41833.rmop)
	c:RegisterEffect(e2)
end
function c41833.fdfilter(c,tp,lc)
	return c:IsFacedown() and c:IsSetCard(SET_SHADDOLL) and c:IsAbleToGraveAsCost()
		and Duel.GetLocationCountFromEx(tp,tp,c,lc)>0
end
function c41833.fdcon(e,c)
	if c==nil then return true end
	local tp=c:GetControler()
	return Duel.IsExistingMatchingCard(c41833.fdfilter,tp,LOCATION_MZONE,0,1,nil,tp,c)
end
function c41833.fdtg(e,tp,eg,ep,ev,re,r,rp,chk,c)
	local g=Duel.GetMatchingGroup(c41833.fdfilter,tp,LOCATION_MZONE,0,nil,tp,c)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_LMATERIAL)
	local tc=g:SelectUnselect(nil,tp,false,true,1,1)
	if tc then
		e:SetLabelObject(tc)
		return true
	end
	return false
end
function c41833.fdop(e,tp,eg,ep,ev,re,r,rp,c)
	local tc=e:GetLabelObject()
	local g=Group.FromCards(tc)
	c:SetMaterial(g)
	Duel.SendtoGrave(g,REASON_MATERIAL+REASON_LINK)
end
function c41833.setcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_LINK)
end
function c41833.setfilter(c)
	return c:IsCode(44394295) and c:IsSSetable()
end
function c41833.settg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(c41833.setfilter,tp,LOCATION_DECK,0,1,nil) end
end
function c41833.setop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
		local g=Duel.SelectMatchingCard(tp,c41833.setfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then
			Duel.SSet(tp,g:GetFirst())
		end
	end
	local e1=Effect.CreateEffect(e:GetHandler())
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e1:SetTargetRange(1,0)
	e1:SetTarget(c41833.splimit)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
end
function c41833.splimit(e,c)
	return c:IsLocation(LOCATION_EXTRA) and not c:IsType(TYPE_FUSION)
end
function c41833.rmcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.CheckLPCost(tp,800) end
	Duel.PayLPCost(tp,800)
end
function c41833.rmtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_GRAVE) and chkc:IsAbleToRemove() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsAbleToRemove,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectTarget(tp,Card.IsAbleToRemove,tp,LOCATION_GRAVE,0,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,g,1,0,0)
end
function c41833.thfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_SHADDOLL) and c:IsAbleToHand()
end
function c41833.rmop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)==0 then return end
	if Duel.IsExistingMatchingCard(c41833.thfilter,tp,LOCATION_REMOVED,0,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(41833,2)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,c41833.thfilter,tp,LOCATION_REMOVED,0,1,1,nil)
		local sc=g:GetFirst()
		if sc and Duel.SendtoHand(sc,nil,REASON_EFFECT)>0 and sc:IsLocation(LOCATION_HAND) then
			Duel.ConfirmCards(1-tp,sc)
			if Duel.IsExistingMatchingCard(Card.IsAbleToGrave,tp,LOCATION_HAND,0,1,nil) then
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
				local hg=Duel.SelectMatchingCard(tp,Card.IsAbleToGrave,tp,LOCATION_HAND,0,1,1,nil)
				if #hg>0 then
					Duel.SendtoGrave(hg,REASON_EFFECT)
				end
			end
		end
	end
end

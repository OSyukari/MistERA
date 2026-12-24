-- Solfachord Idol Trainee Primoa (39836)
-- JP 39836_ドレミアイドル研修生・プリモア.ERB
local s,id=GetID()
local SET_DOREMI_IDOL=SET_DOREMI_IDOL or 0xe78
local SET_SOLFACHORD=SET_SOLFACHORD or 0x162

function s.initial_effect(c)
	Era.Doremi.RegisterPendulumEffect(c,id,true)
	-- ① Main Phase Quick Effect: target 1 other face-up "Solfachord Idol" Pendulum Monster Card you control; apply its ① Monster Effect ignoring conditions
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,1))
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_MZONE)
	e1:SetHintTiming(0,TIMING_MAIN_END)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.cpcon)
	e1:SetTarget(s.cptg)
	e1:SetOperation(s.cpop)
	c:RegisterEffect(e1)
	-- Hidden End Phase: FansAttack when alone with her fan
	Era.Doremi.RegisterFansAttack(c,id)
end

function s.cpcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return ph==PHASE_MAIN1 or ph==PHASE_MAIN2
end
function s.cpfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_DOREMI_IDOL) and c:IsOriginalType(TYPE_PENDULUM)
		and not c:IsCode(id)
end
function s.cptg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local c=e:GetHandler()
	if chkc then return chkc:IsOnField() and chkc:IsControler(tp) and chkc~=c and s.cpfilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(s.cpfilter,tp,LOCATION_ONFIELD,0,1,c) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	Duel.SelectTarget(tp,s.cpfilter,tp,LOCATION_ONFIELD,0,1,1,c)
end
function s.cpop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsFaceup() then return end
	local code=tc:GetOriginalCode()
	if code==39830 then
		-- Cutia ①: Synchro/Link Summon using a "Solfachord Idol" monster you control
		if Era.Doremi.CanExSummon(tp) then
			Era.Doremi.DoExSummon(tp)
		end
	elseif code==39831 then
		-- Dreamia has no on-summon ① effect; JP L234-239 Primoa gets confused (no-op)
	elseif code==39832 then
		-- Eliteia ① (ignoring Lv4+ condition): search 1 "Solfachord" S/T
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,function(mc)
			return mc:IsSetCard(SET_SOLFACHORD) and mc:IsType(TYPE_SPELL+TYPE_TRAP) and mc:IsAbleToHand()
		end,tp,LOCATION_DECK,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,g)
		end
	elseif code==39833 then
		-- Fancia ①: place 1 "Solfachord Idol" Pendulum Monster (except Fancia) from Deck in PZone
		if Duel.CheckLocation(tp,LOCATION_PZONE,0) or Duel.CheckLocation(tp,LOCATION_PZONE,1) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
			local g=Duel.SelectMatchingCard(tp,function(mc)
				return mc:IsSetCard(SET_DOREMI_IDOL) and mc:IsType(TYPE_PENDULUM) and not mc:IsCode(39833) and not mc:IsForbidden()
			end,tp,LOCATION_DECK,0,1,1,nil)
			if #g>0 then
				Duel.MoveToField(g:GetFirst(),tp,tp,LOCATION_PZONE,POS_FACEUP,true)
			end
		end
	elseif code==39834 then
		-- Gracia ①: add 1 "Solfachord" card from GY to hand
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(function(mc)
			return mc:IsSetCard(SET_SOLFACHORD) and mc:IsAbleToHand()
		end),tp,LOCATION_GRAVE,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,g)
		end
	elseif code==39835 then
		-- Angelia ①: JP L205-218 makes the opponent monster a Primoa Fan (id=39836)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
		local g=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil)
		if #g>0 then
			Era.Doremi.AddFan(c,tp,g:GetFirst(),id)
		end
	end
end

-- ビーストデザイア・オブ・プレイ
local s,id=GetID()
local SET_BL=SET_BESTIAL_LUST or 0xe6e
local FLAG_BM=ERA_FLAG_BROODMARE or 0xe0f7
function s.initial_effect(c)
	--Hand activation during opponent's Battle Phase if opponent controls a face-up female monster
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetCode(EFFECT_QP_ACT_IN_NTPHAND)
	e0:SetCondition(s.handcon)
	c:RegisterEffect(e0)
	--① Target 1 Bestial Lust monster you control; return it to hand, and if you do, place 1 opponent face-up female in your SZone as Broodmare
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.captg)
	e1:SetOperation(s.capop)
	c:RegisterEffect(e1)
	--② End Phase in GY: shuffle self + 1 Bestial Lust monster in GY into Deck, draw 1
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_TODECK+CATEGORY_DRAW)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetTarget(s.drtg)
	e2:SetOperation(s.drop)
	c:RegisterEffect(e2)
end
function s.handcon(e)
	local ph=Duel.GetCurrentPhase()
	return ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE
		and Duel.IsExistingMatchingCard(Era.FemaleFilter,e:GetHandlerPlayer(),0,LOCATION_MZONE,1,nil)
end
function s.thfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_BL) and c:IsAbleToHand()
end
function s.captg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_MZONE) and s.thfilter(chkc) end
	local ft=Duel.GetLocationCount(tp,LOCATION_SZONE)
	if e:IsHasType(EFFECT_TYPE_ACTIVATE) and not e:GetHandler():IsLocation(LOCATION_SZONE) then ft=ft-1 end
	if chk==0 then return ft>0 and Duel.IsExistingTarget(s.thfilter,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RTOHAND)
	local g=Duel.SelectTarget(tp,s.thfilter,tp,LOCATION_MZONE,0,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,g,1,0,0)
end
function s.placeBroodmare(tc,tp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 or not Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
		return false
	end
	local reset=RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET
	local e1=Effect.CreateEffect(tc)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e1:SetCode(EFFECT_CHANGE_TYPE)
	e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
	e1:SetReset(reset)
	tc:RegisterEffect(e1)
	tc:RegisterFlagEffect(FLAG_BM,reset,0,1)
	return true
end
function s.capop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local beast=Duel.GetFirstTarget()
	if not beast or not beast:IsRelateToEffect(e) then return end
	if Duel.SendtoHand(beast,nil,REASON_EFFECT)>0 and beast:IsLocation(LOCATION_HAND+LOCATION_EXTRA)
		and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
		local tc=Duel.SelectMatchingCard(tp,Era.FemaleFilter,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
		if tc and s.placeBroodmare(tc,tp) then
			Era.Trigger(c,"capture",tc,0,beast,tp)
		end
	end
end
function s.tdfilter(c)
	return c:IsSetCard(SET_BL) and c:IsType(TYPE_MONSTER) and c:IsAbleToDeck()
end
function s.drtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local c=e:GetHandler()
	if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_GRAVE) and s.tdfilter(chkc) end
	if chk==0 then return c:IsAbleToDeck() and Duel.IsPlayerCanDraw(tp,1)
		and Duel.IsExistingTarget(s.tdfilter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectTarget(tp,s.tdfilter,tp,LOCATION_GRAVE,0,1,1,nil)
	g:AddCard(c)
	Duel.SetOperationInfo(0,CATEGORY_TODECK,g,2,0,0)
	Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
end
function s.drop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not c:IsRelateToEffect(e) or not tc or not tc:IsRelateToEffect(e) then return end
	local g=Group.FromCards(c,tc)
	if Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0
		and g:IsExists(Card.IsLocation,1,nil,LOCATION_DECK+LOCATION_EXTRA) then
		Duel.Draw(tp,1,REASON_EFFECT)
	end
end

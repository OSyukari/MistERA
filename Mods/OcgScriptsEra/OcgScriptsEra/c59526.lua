-- Slave Prediction Princess Bibliomuse (59526)
-- JP 59526_隷占術姫ビブリオムーサ.ERB
local s,id=GetID()
local SET_PP=SET_PREDICTIONPRINCESS or 0xcc
local RITUAL=79526

function s.initial_effect(c)
	aux.AddCodeList(c,RITUAL)
	-- ① HOPT hand ignition: reveal & shuffle self into Deck, search Slave Prediction Ritual + 1 other Prediction Princess monster, discard 1, lock SS to Prediction Princess
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TODECK+CATEGORY_TOHAND+CATEGORY_SEARCH+CATEGORY_HANDES)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,id)
	e1:SetCost(s.thcost)
	e1:SetTarget(s.thtg)
	e1:SetOperation(s.thop)
	c:RegisterEffect(e1)
	-- ② Cannot be used as Fusion/Synchro/Xyz/Link Material while controller controls no other Prediction Princess Monster Cards
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e2:SetCode(EFFECT_CANNOT_BE_FUSION_MATERIAL)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCondition(s.matcon)
	e2:SetValue(1)
	c:RegisterEffect(e2)
	local e3=e2:Clone()
	e3:SetCode(EFFECT_CANNOT_BE_SYNCHRO_MATERIAL)
	c:RegisterEffect(e3)
	local e4=e2:Clone()
	e4:SetCode(EFFECT_CANNOT_BE_XYZ_MATERIAL)
	c:RegisterEffect(e4)
	local e5=e2:Clone()
	e5:SetCode(EFFECT_CANNOT_BE_LINK_MATERIAL)
	c:RegisterEffect(e5)
	-- ③ While opponent controls a face-up Level 9 or Rank 9 Prediction Princess monster (other than Bibliomuse), negate effects of controller's non-Prediction Princess monsters
	local e6=Effect.CreateEffect(c)
	e6:SetType(EFFECT_TYPE_FIELD)
	e6:SetCode(EFFECT_DISABLE)
	e6:SetRange(LOCATION_MZONE)
	e6:SetTargetRange(LOCATION_MZONE,0)
	e6:SetCondition(s.discon)
	e6:SetTarget(s.distg)
	c:RegisterEffect(e6)
end

function s.thcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return not e:GetHandler():IsPublic() end
	Duel.ConfirmCards(1-tp,e:GetHandler())
end
function s.ritfilter(c)
	return c:IsCode(RITUAL) and c:IsAbleToHand()
end
function s.ppfilter(c)
	return c:IsSetCard(SET_PP) and c:IsType(TYPE_MONSTER) and not c:IsCode(id) and c:IsAbleToHand()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToDeck()
		and Duel.IsExistingMatchingCard(s.ritfilter,tp,LOCATION_DECK,0,1,nil)
		and Duel.IsExistingMatchingCard(s.ppfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,c,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,2,tp,LOCATION_DECK)
	Duel.SetOperationInfo(0,CATEGORY_HANDES,nil,0,tp,1)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g1=Duel.SelectMatchingCard(tp,s.ritfilter,tp,LOCATION_DECK,0,1,1,nil)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g2=Duel.SelectMatchingCard(tp,s.ppfilter,tp,LOCATION_DECK,0,1,1,nil)
		g1:Merge(g2)
		if #g1>0 and Duel.SendtoHand(g1,nil,REASON_EFFECT)>0 then
			Duel.ConfirmCards(1-tp,g1)
			Duel.ShuffleHand(tp)
			if Duel.GetFieldGroupCount(tp,LOCATION_HAND,0)>0 then
				Duel.BreakEffect()
				Duel.DiscardHand(tp,nil,1,1,REASON_EFFECT+REASON_DISCARD)
			end
		end
	end
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e1:SetTargetRange(1,0)
	e1:SetTarget(function(_,tc) return not tc:IsSetCard(SET_PP) end)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
end

function s.otherPpFilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_PP) and c:IsOriginalType(TYPE_MONSTER) and not c:IsCode(id)
end
function s.matcon(e)
	local c=e:GetHandler()
	return not Duel.IsExistingMatchingCard(s.otherPpFilter,c:GetControler(),LOCATION_ONFIELD,0,1,c)
end

function s.oppLv9Pp(c)
	return c:IsFaceup() and c:IsSetCard(SET_PP) and not c:IsCode(id)
		and (c:IsLevel(9) or c:IsRank(9))
end
function s.discon(e)
	return Duel.IsExistingMatchingCard(s.oppLv9Pp,e:GetHandlerPlayer(),0,LOCATION_MZONE,1,nil)
end
function s.distg(e,c)
	return not c:IsSetCard(SET_PP)
end

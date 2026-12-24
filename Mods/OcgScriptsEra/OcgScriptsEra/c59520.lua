-- Slave Prediction Princess Tarotslave (59520)
-- JP 59520_隷占術姫タロットスレイブ.ERB
local s,id=GetID()
local SET_PP=SET_PREDICTIONPRINCESS or 0xcc
local BIBLIO=59526

function s.initial_effect(c)
	c:EnableReviveLimit()
	-- 2 Level 9 Fairy monsters, or once per turn overlay on 1 face-down Defense "Prediction Princess" Ritual Monster
	aux.AddXyzProcedure(c,aux.FilterBoolFunction(Card.IsRace,RACE_FAIRY),9,2,s.ovfilter,aux.Stringid(id,0),2,s.xyzop)
	-- ① Mandatory on Special Summon: flip all face-down Defense monsters to face-up Defense; if face-up Bibliomuse on field, trigger ss
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,1))
	e1:SetCategory(CATEGORY_POSITION)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetTarget(s.postg)
	e1:SetOperation(s.posop)
	c:RegisterEffect(e1)
	-- ② Soft OPT at start of either turn: detach 1; look at opp hand, shuffle 1 to Deck, trigger turnStart
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,2))
	e2:SetCategory(CATEGORY_TODECK)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_DRAW)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1)
	e2:SetCost(s.tdcost)
	e2:SetTarget(s.tdtg)
	e2:SetOperation(s.tdop)
	c:RegisterEffect(e2)
	-- ③ Up to 10 times per turn: when you activate another Prediction Princess monster or Prediction Princess Ritual Spell while face-up Bibliomuse is on field -> trigger chain
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,3))
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_CHAINING)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(10,id)
	e3:SetCondition(s.chcon)
	e3:SetOperation(s.chop)
	c:RegisterEffect(e3)
end

function s.ovfilter(c)
	return c:IsPosition(POS_FACEDOWN_DEFENSE) and c:IsSetCard(SET_PP) and c:IsOriginalType(TYPE_RITUAL)
end
function s.xyzop(e,tp,chk)
	if chk==0 then return Duel.GetFlagEffect(tp,id)==0 end
	Duel.RegisterFlagEffect(tp,id,RESET_PHASE+PHASE_END,EFFECT_FLAG_OATH,1)
end

function s.bibliofilter(c)
	return c:IsFaceup() and c:IsCode(BIBLIO)
end

function s.postg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	local g=Duel.GetMatchingGroup(Card.IsPosition,tp,LOCATION_MZONE,LOCATION_MZONE,nil,POS_FACEDOWN_DEFENSE)
	Duel.SetOperationInfo(0,CATEGORY_POSITION,g,#g,0,0)
end
function s.posop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(Card.IsPosition,tp,LOCATION_MZONE,LOCATION_MZONE,nil,POS_FACEDOWN_DEFENSE)
	if #g>0 then
		Duel.ChangePosition(g,POS_FACEUP_DEFENSE)
	end
	if Duel.IsExistingMatchingCard(s.bibliofilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) then
		Era.Trigger(c,"ss",nil,0,nil,tp)
	end
end

function s.tdcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():CheckRemoveOverlayCard(tp,1,REASON_COST) end
	e:GetHandler():RemoveOverlayCard(tp,1,1,REASON_COST)
end
function s.tdtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetFieldGroupCount(tp,0,LOCATION_HAND)>0 end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,1-tp,LOCATION_HAND)
end
function s.tdop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local hg=Duel.GetFieldGroup(tp,0,LOCATION_HAND)
	if #hg==0 then return end
	Duel.ConfirmCards(tp,hg)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local sg=hg:Select(tp,1,1,nil)
	if #sg>0 and Duel.SendtoDeck(sg,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0 then
		local hasBiblio=Duel.IsExistingMatchingCard(s.bibliofilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) and 1 or 0
		Era.Trigger(c,"turnStart",nil,hasBiblio,nil,tp)
	end
end

function s.chcon(e,tp,eg,ep,ev,re,r,rp)
	if rp~=tp then return false end
	local rc=re:GetHandler()
	if rc==e:GetHandler() or not rc:IsSetCard(SET_PP) then return false end
	if not (re:IsActiveType(TYPE_MONSTER) or re:IsActiveType(TYPE_SPELL)) then return false end
	return Duel.IsExistingMatchingCard(s.bibliofilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil)
end
function s.chop(e,tp,eg,ep,ev,re,r,rp)
	Era.Trigger(e:GetHandler(),"chain",nil,0,nil,tp)
end

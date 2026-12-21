--隷属のエンブレーマ (Emblema of Enslavement)
local s,id,o=GetID()
function s.initial_effect(c)
	--① Arouse 1 face-up non-aroused female monster on either field until End Phase; if opponent's, draw 2
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DRAW)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② GY Ignition (HOPT): banish 1 face-up female card from either S/T Zone, and if you do, add this card to hand
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_REMOVE+CATEGORY_TOHAND)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id)
	e2:SetTarget(s.thtg)
	e2:SetOperation(s.thop)
	c:RegisterEffect(e2)
end
function s.arfilter(c)
	return Era.FemaleFilter(c) and not Era.IsAroused(c)
end
function s.pickdoer(tp,fallback,exclude)
	local exCode=exclude and Era.OriginCode(exclude) or 0
	local function ok(tc) return exCode==0 or Era.OriginCode(tc)~=exCode end
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_INDECENTURION) and ok(tc) end,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsSetCard(SET_CENTURION) and ok(tc) end,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and ok(tc) end,tp,LOCATION_MZONE,0,nil)
	if #g>0 then return g:GetFirst() end
	g=Duel.GetMatchingGroup(function(tc) return tc:IsType(TYPE_MONSTER) and ok(tc) end,tp,LOCATION_GRAVE,0,nil)
	if #g>0 then return g:GetFirst() end
	return fallback
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.arfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local g=Duel.SelectMatchingCard(tp,s.arfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
	local tc=g:GetFirst()
	if not tc then return end
	local isOpp=tc:IsControler(1-tp)
	local doer=s.pickdoer(tp,e:GetHandler(),tc)
	Era.GrantTouch(tc,true)
	Era.SetAroused(tc,e:GetHandler(),RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END,false,doer)
	Era.Trigger(e:GetHandler(),"brand",tc,0,e:GetHandler())
	if isOpp then
		Duel.Draw(tp,2,REASON_EFFECT)
	end
end
function s.stfilter(c)
	return c:IsFaceup() and Era.IsFemale(c) and c:IsAbleToRemove()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToHand()
		and Duel.IsExistingMatchingCard(s.stfilter,tp,LOCATION_SZONE,LOCATION_SZONE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,PLAYER_ALL,LOCATION_SZONE)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,c,1,0,0)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,s.stfilter,tp,LOCATION_SZONE,LOCATION_SZONE,1,1,nil)
	if #g>0 and Duel.Remove(g,POS_FACEUP,REASON_EFFECT)>0 and c:IsRelateToEffect(e) then
		Duel.SendtoHand(c,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,c)
	end
end
